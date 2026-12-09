using System;
using System.Diagnostics;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Combat
{
    /// <summary>
    /// 技能脚本数据（P9-4.12，对齐原版 XScriptData）。
    /// 只声明钩子名与超时阈值；具体逻辑由 Lua 或 C# 钩子注册。
    /// </summary>
    [Serializable]
    public sealed class XScriptData
    {
        public bool Enabled = true;

        public string StartHook = "skill_start";
        public string UpdateHook = "skill_update";
        public string ResultHook = "skill_result";
        public string StopHook = "skill_stop";

        /// <summary>单次钩子超时告警阈值（毫秒，仅告警不中断）。</summary>
        public float TimeoutMilliseconds = 50f;
    }

    /// <summary>
    /// 技能脚本钩子运行时（P9-4.12）：
    ///   - Start/Update/Result/Stop 四个生命周期钩子；
    ///   - 默认转发到 LuaScriptService.InvokeHook（C# 钩子无需 Lua VM 也可用）；
    ///   - Lua 不可用时只告警一次、降级为空实现，不阻塞战斗；
    ///   - 钩子异常/超时只告警并计数，不向战斗层抛异常。
    /// </summary>
    public sealed class XSkillScriptHooks
    {
        private readonly Stopwatch _watch = new Stopwatch();
        private bool _warnedFallback;

        // 原版 Logical.Exstring（扩展脚本标签，如 trap/callguys/zhaohuan/aicommand:...）：
        // 施法累计时间到 Exstring_At 时刻触发一次 Exstring_<name> 钩子
        private readonly string _exstring;
        private readonly float _exstringAt;
        private float _elapsed;
        private bool _exstringFired;

        public XSkillScriptHooks(XSkillData skill, Func<string, object[], object> invoker = null)
        {
            this.SkillId = skill != null ? skill.Id : 0;
            this.Data = skill != null ? skill.Script : null;
            this.Invoker = invoker;
            XSkillLogicalData logical = skill != null ? skill.Logical : null;
            this._exstring = logical != null ? logical.Exstring : null;
            this._exstringAt = logical != null ? logical.Exstring_At : 0f;
        }

        public int SkillId { get; private set; }

        public XScriptData Data { get; set; }

        /// <summary>自定义调用器（测试注入）；为空时走默认调用器。</summary>
        /// <summary>
        /// P6-3b asmdef 拆分：默认脚本调用器由 NewFramework.Lua 程序集注入
        /// （XSkillHookInstaller，RuntimeInitializeOnLoadMethod BeforeSceneLoad），
        /// 本类型不再直接引用 LuaScriptService（避免 Runtime → Lua 程序集依赖环）。
        /// </summary>
        public static Func<string, object[], object> DefaultInvoker;
        public Func<string, object[], object> Invoker;

        public int StartCount { get; private set; }
        public int UpdateCount { get; private set; }
        public int ResultCount { get; private set; }
        public int StopCount { get; private set; }
        /// <summary>Exstring 扩展脚本已触发次数（0 或 1）。</summary>
        public int ExstringCount { get; private set; }
        public int Errors { get; private set; }
        public int TimeoutCount { get; private set; }
        public int FallbackWarnings { get; private set; }

        public bool Enabled => this.Data != null && this.Data.Enabled;

        /// <summary>是否处于一次技能脚本生命周期内（Begin 之后、End 之前）。</summary>
        public bool IsRunning { get; private set; }

        public void Begin()
        {
            if (this.IsRunning) return;

            this.IsRunning = true;
            this._elapsed = 0f;
            this._exstringFired = false;
            this.StartCount++;
            this.Invoke(this.Data != null ? this.Data.StartHook : null, this.SkillId);
        }

        public void Update(float deltaTime)
        {
            if (!this.IsRunning) return;

            this._elapsed += Mathf.Max(0f, deltaTime);
            this.UpdateCount++;
            this.Invoke(this.Data != null ? this.Data.UpdateHook : null, this.SkillId, deltaTime);

            // 原版 Exstring_At：施法累计时间到点触发一次扩展脚本钩子 Exstring_<标签原文>
            // （标签如 trap/callguys/zhaohuan/aicommand:-1:burrow:1011，由 Lua 侧决定是否注册）
            if (!this._exstringFired && !string.IsNullOrEmpty(this._exstring)
                && this._elapsed >= this._exstringAt)
            {
                this._exstringFired = true;
                this.ExstringCount++;
                this.InvokeRaw("Exstring_" + this._exstring, this.SkillId, this._elapsed);
            }
        }

        public void Result(int segmentIndex, float damage)
        {
            if (!this.IsRunning) return;

            this.ResultCount++;
            this.Invoke(this.Data != null ? this.Data.ResultHook : null, this.SkillId, segmentIndex, damage);
        }

        public void End()
        {
            if (!this.IsRunning) return;

            this.IsRunning = false;
            this.StopCount++;
            this.Invoke(this.Data != null ? this.Data.StopHook : null, this.SkillId);
        }

        private void Invoke(string hook, params object[] args)
        {
            if (!this.Enabled || string.IsNullOrEmpty(hook)) return;
            this.InvokeRaw(hook, args);
        }

        /// <summary>跳过 Script.Enabled 守卫的直接调用（Exstring 属 Logical，独立于 Script 节点存在）。</summary>
        private void InvokeRaw(string hook, params object[] args)
        {
            if (string.IsNullOrEmpty(hook)) return;

            if (this.Invoker == null && DefaultInvoker == null)
            {
                if (!this._warnedFallback)
                {
                    this._warnedFallback = true;
                    this.FallbackWarnings++;
                    XDebug.singleton.AddWarningLog(
                        "[XSkillScriptHooks] Lua 不可用，技能脚本钩子降级为空实现: ", hook);
                }
            }

            try
            {
                this._watch.Reset();
                this._watch.Start();

                if (this.Invoker != null) this.Invoker(hook, args);
                else DefaultInvoker(hook, args);

                this._watch.Stop();
                float timeout = this.Data != null ? this.Data.TimeoutMilliseconds : 50f;
                if (timeout > 0f && this._watch.Elapsed.TotalMilliseconds > timeout)
                {
                    this.TimeoutCount++;
                    XDebug.singleton.AddWarningLog(
                        "[XSkillScriptHooks] 脚本钩子超时: " + hook +
                        " " + this._watch.Elapsed.TotalMilliseconds.ToString("F1") + "ms");
                }
            }
            catch (Exception e)
            {
                this.Errors++;
                XDebug.singleton.AddWarningLog(
                    "[XSkillScriptHooks] 脚本钩子异常已降级: " + hook + " " + e.Message);
            }
        }
    }
}
