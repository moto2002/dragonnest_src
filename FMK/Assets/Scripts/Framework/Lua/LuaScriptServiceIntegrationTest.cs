using System.Collections.Generic;
using NewFramework.Combat;
using NewFramework.Core;

namespace NewFramework.Lua
{
    /// <summary>
    /// P9-4.85 LuaScriptService 集成测试（真实 xLua 运行时，仅 Play 模式可用）。
    /// 覆盖：DoString/Call/SetGlobal 往返、InvokeHook → Lua 全局函数、C# 钩子优先级、
    ///       以及"SklillDataLoader 脚本数据 → 技能运行时 Result 事件 → 脚本钩子 → Lua 函数"整条链路。
    ///
    /// 未接入 Lua（编辑模式）时输出 SKIP，不计入通过数。
    /// 调用：NewFramework.Lua.LuaScriptServiceIntegrationTest.RunAll()
    /// </summary>
    public static class LuaScriptServiceIntegrationTest
    {
        private const float Dt = 0.02f;

        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        private const string CleanupChunk =
            "__itg_add=nil __itg_hook=nil __itg_val=nil __itg_args=nil __itg_count=nil " +
            "__itg_cb=nil __itg_ret=nil __itg_multi=nil __itg_missing_global_xyz=nil CallBomber=nil";

        public static string RunAll()
        {
            LuaScriptService lua = LuaScriptService.singleton;
            if (lua == null || !lua.IsAvailable)
            {
                string skip = "[P9-4.85] LuaScriptService 集成测试 SKIP（Lua 运行时未接入，需 Play 模式）";
                XDebug.singleton.AddLog(skip);
                return skip;
            }

            _pass = 0;
            _total = 0;
            _failures.Clear();

            try
            {
                TestRealVmRoundTrip(lua);
                TestInvokeHookToLua(lua);
                TestCSharpPrecedence(lua);
                TestCSharpBridgeToLua(lua);
                TestMultiReturnAndMissing(lua);
                TestSkillScriptPipeline(lua);
            }
            finally
            {
                // 清理测试注入的 Lua 全局与 C# 钩子，避免污染运行中的游戏
                lua.UnregisterHook("__itg_hook");
                try { lua.DoString(CleanupChunk, "itg_cleanup"); }
                catch (System.Exception) { /* 清理失败不影响测试结论 */ }
            }

            bool ok = _pass == _total;
            string summary = "[P9-4.85] LuaScriptService 集成测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.85] 失败: " + _failures[i]);
            return summary;
        }

        /// <summary>真实 xLua：执行脚本、函数调用、全局变量往返。</summary>
        private static void TestRealVmRoundTrip(LuaScriptService lua)
        {
            bool compiled = lua.DoString(
                "function __itg_add(a, b) return a + b end __itg_val = 0", "itg_roundtrip");
            Check(compiled, "真实运行时：DoString 编译执行");

            object[] sum = lua.Call("__itg_add", 2, 3);
            Check(sum != null && sum.Length > 0 && System.Convert.ToInt32(sum[0]) == 5,
                  "真实运行时：Call 返回 2+3=5");

            lua.SetGlobal("__itg_val", 9);
            Check(System.Convert.ToInt32(lua.GetGlobal("__itg_val")) == 9,
                  "真实运行时：SetGlobal/GetGlobal 往返");
        }

        /// <summary>InvokeHook 回退到 Lua 全局函数，并透传参数。</summary>
        private static void TestInvokeHookToLua(LuaScriptService lua)
        {
            bool compiled = lua.DoString(
                "__itg_args = nil; function __itg_hook(a, b, c) " +
                "__itg_args = tostring(a) .. '|' .. tostring(b) .. '|' .. tostring(c) end",
                "itg_hook");
            Check(compiled, "Lua 钩子：脚本已加载");

            Check(lua.InvokeHook("__itg_hook", "a", "b", "c"), "Lua 钩子：InvokeHook 命中全局函数");
            Check(object.Equals(lua.GetGlobal("__itg_args"), "a|b|c"), "Lua 钩子：参数透传 a|b|c");
        }

        /// <summary>C# 注册钩子优先于同名 Lua 函数。</summary>
        private static void TestCSharpPrecedence(LuaScriptService lua)
        {
            int csharp = 0;
            lua.RegisterHook("__itg_hook", args => csharp++);

            Check(lua.InvokeHook("__itg_hook", "x", "y", "z"), "优先级：C# 钩子命中");
            Check(csharp == 1, "优先级：C# 钩子计数 1");
            Check(object.Equals(lua.GetGlobal("__itg_args"), "a|b|c"),
                  "优先级：C# 命中时未调用同名 Lua 函数");

            lua.UnregisterHook("__itg_hook");
            Check(lua.InvokeHook("__itg_hook", "1", "2", "3"), "优先级：注销后回退 Lua");
            Check(object.Equals(lua.GetGlobal("__itg_args"), "1|2|3"), "优先级：回退后 Lua 收到新参数");
        }

        /// <summary>C# 函数注册到 Lua 后由脚本调用：参数与返回值双向传递。</summary>
        private static void TestCSharpBridgeToLua(LuaScriptService lua)
        {
            int received = -1;
            lua.SetGlobalFunction("__itg_cb", args =>
            {
                if (args != null && args.Length > 0) received = System.Convert.ToInt32(args[0]);
                return 7;
            });

            Check(lua.DoString("__itg_ret = __itg_cb(5)", "itg_cb_call"), "C#↔Lua：Lua 调用 C# 函数");
            Check(received == 5, "C#↔Lua：C# 收到参数 5，实际 " + received);
            Check(System.Convert.ToInt32(lua.GetGlobal("__itg_ret")) == 7, "C#↔Lua：Lua 收到返回值 7");
        }

        /// <summary>多返回值与缺失全局的表现。</summary>
        private static void TestMultiReturnAndMissing(LuaScriptService lua)
        {
            Check(lua.DoString("function __itg_multi(a, b) return a + b, a * b end", "itg_multi"),
                  "真实运行时：多返回值函数已加载");
            object[] result = lua.Call("__itg_multi", 2, 4);
            Check(result != null && result.Length == 2
                  && System.Convert.ToInt32(result[0]) == 6
                  && System.Convert.ToInt32(result[1]) == 8,
                  "真实运行时：多返回值 6/8");
            Check(lua.GetGlobal("__itg_missing_global_xyz") == null,
                  "真实运行时：缺失全局返回 null");
        }

        /// <summary>XML Script → 编译数据 → 运行时 Result 事件 → XSkillScriptHooks → Lua 函数。</summary>
        private static void TestSkillScriptPipeline(LuaScriptService lua)
        {
            SkillEntry entry;
            SkillLibrary.TryGet("player_cleric_attack_chongjizhishou", out entry);
            Check(entry != null && entry.Data != null && entry.Data.Script != null,
                  "技能链路：冲击之手带脚本数据");
            if (entry == null || entry.Data == null || entry.Data.Script == null) return;

            Check(lua.DoString("__itg_count = 0; function CallBomber(a, b, c) " +
                               "__itg_count = __itg_count + 1 end", "itg_skill_hook"),
                  "技能链路：Lua CallBomber 已注册");

            var hooks = new XSkillScriptHooks(entry.Data);
            hooks.Begin();
            hooks.Update(Dt);
            hooks.Result(0, 10f);
            hooks.End();
            Check(System.Convert.ToInt32(lua.GetGlobal("__itg_count")) == 1,
                  "技能链路：Result 钩子经 LuaScriptService 调用到 Lua");
            Check(hooks.StartCount == 1 && hooks.UpdateCount == 1
                  && hooks.ResultCount == 1 && hooks.StopCount == 1,
                  "技能链路：钩子生命周期计数");

            // 运行时事件驱动：Result 事件触发 → 钩子 → Lua（重新开一轮生命周期）
            hooks.Begin();
            var runtime = XSkillRuntimeFactory.Create(entry.Data);
            runtime.Machine.OnSkillEventBegin += evt =>
            {
                if (evt != null && evt.Type == XSkillEventType.Result)
                    hooks.Result(runtime.Machine.SegmentIndex, 0f);
            };

            string reason;
            Check(runtime.TryCast(out reason), "技能链路：运行时起手成功");
            for (int i = 0; i < 60; i++) runtime.Tick(Dt);

            Check(System.Convert.ToInt32(lua.GetGlobal("__itg_count")) == 2,
                  "技能链路：运行时 Result 事件再次触发 Lua 钩子");
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.85] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.85] FAIL " + label);
            }
        }
    }
}
