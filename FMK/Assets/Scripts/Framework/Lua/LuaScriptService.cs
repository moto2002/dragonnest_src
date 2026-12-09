using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NewFramework.AssetBundle;
using NewFramework.Core;

namespace NewFramework.Lua
{
    /// <summary>
    /// Lua 脚本服务（原版 HotfixManager / LuaScriptMgr 的框架层收口）。
    ///
    /// 两个能力：
    ///   1. 脚本执行：DoString / DoFile（从资源层读，支持热更 bundle）/ Call / 全局变量；
    ///   2. 热更钩子：RegisterHook / InvokeHook —— 不依赖 Lua 存在，C# 侧也可注册与调用，
    ///      便于“先接 C# 逻辑，后补 Lua 实现”的平滑迁移。
    ///
    /// 运行时通过 <see cref="Initialize"/> 注入；未注入时 IsAvailable=false，
    /// 所有脚本调用安全失败（返回 false/null）并给出日志，不会抛异常。
    /// </summary>
    public sealed class LuaScriptService : Singleton<LuaScriptService>, IXInterface
    {
        // —— IXInterface（可注册进 InterfaceRegistry）——
        public bool Deprecated { get; set; }
        public void OnAttach() { }
        public void OnDetach() { }

        private ILuaVM _vm;
        private string _lastLocation;
        private readonly Dictionary<string, Action<object[]>> _hooks = new Dictionary<string, Action<object[]>>();

        public bool IsAvailable => _vm != null && _vm.IsAvailable;
        public ILuaVM VM => _vm;

        /// <summary>最近一次成功执行的脚本位置（热重载用）。</summary>
        public string LastScript => _lastLocation;

        public int HookCount => _hooks.Count;

        /// <summary>脚本执行异常（不抛出，交给上层决策）。</summary>
        public event Action<string> OnScriptError;

        // ============================================================
        //  运行时
        // ============================================================

        public void Initialize(ILuaVM vm)
        {
            _vm = vm;
            XDebug.singleton.AddLog("[Lua] 运行时: ",
                vm == null ? "未接入（C# 钩子仍可用）" : vm.GetType().Name);

            if (_vm != null && _vm.IsAvailable)
            {
                // 脚本可调用 Lua_Reload() 热重载最近一次执行的脚本
                _vm.SetGlobalFunction("Lua_Reload", delegate (object[] args) { return Reload(); });

                // P9-2.2：脚本热修 —— Hotfix_Apply(version) 异步启动补丁应用，Hotfix_Status() 查询状态
                _vm.SetGlobalFunction("Hotfix_Apply", delegate (object[] args)
                {
                    string version = args != null && args.Length > 0 ? args[0]?.ToString() : null;
                    HotfixManager.singleton.Apply(version);
                    return HotfixManager.singleton.StatusText;
                });
                _vm.SetGlobalFunction("Hotfix_Status", delegate (object[] args)
                {
                    return HotfixManager.singleton.StatusText;
                });
            }
        }

        public bool DoString(string chunk, string chunkName = "chunk")
        {
            if (string.IsNullOrEmpty(chunk)) return false;
            if (!IsAvailable)
            {
                XDebug.singleton.AddWarningLog("[Lua] 未接入运行时，忽略脚本: ", chunkName);
                return false;
            }

            try { return _vm.DoString(chunk, chunkName); }
            catch (Exception ex)
            {
                RaiseError(chunkName + ": " + ex.Message);
                return false;
            }
        }

        /// <summary>从资源层读取并执行脚本（热修 overrides → 热更 bundle → Resources → 磁盘）。</summary>
        public bool DoFile(string location)
        {
            if (string.IsNullOrEmpty(location)) return false;

            // P9-2.2：热修补丁优先（HotfixManager 注入的内存 overrides）
            if (HotfixManager.singleton.TryGetOverride(location, out string hotfixContent))
            {
                bool hotfixOk = DoString(hotfixContent, location + "(hotfix)");
                if (hotfixOk) _lastLocation = location;
                return hotfixOk;
            }

            using (var ms = new MemoryStream())
            {
                if (!XResourceLoaderMgr.ReadText(location, ms))
                {
                    XDebug.singleton.AddWarningLog("[Lua] 脚本读取失败: ", location);
                    return false;
                }

                bool ok = DoString(Encoding.UTF8.GetString(ms.ToArray()), location);
                if (ok) _lastLocation = location;
                return ok;
            }
        }

        /// <summary>重新执行最近一次成功加载的脚本（Lua 侧表现层热重载）。</summary>
        public bool Reload()
        {
            if (string.IsNullOrEmpty(_lastLocation))
            {
                XDebug.singleton.AddWarningLog("[Lua] 暂无可重载的脚本");
                return false;
            }

            XDebug.singleton.AddLog("[Lua] 热重载: ", _lastLocation);
            return DoFile(_lastLocation);
        }

        public object[] Call(string function, params object[] args)
        {
            if (string.IsNullOrEmpty(function)) return null;
            if (!IsAvailable)
            {
                XDebug.singleton.AddWarningLog("[Lua] 未接入运行时，忽略调用: ", function);
                return null;
            }

            try { return _vm.Call(function, args); }
            catch (Exception ex)
            {
                RaiseError(function + ": " + ex.Message);
                return null;
            }
        }

        public void SetGlobal(string name, object value)
        {
            if (IsAvailable && !string.IsNullOrEmpty(name)) _vm.SetGlobal(name, value);
        }

        public object GetGlobal(string name)
            => IsAvailable && !string.IsNullOrEmpty(name) ? _vm.GetGlobal(name) : null;

        /// <summary>注册一个可由脚本直接调用的 C# 函数（未接入运行时安全忽略）。</summary>
        public void SetGlobalFunction(string name, Func<object[], object> function)
        {
            if (IsAvailable && !string.IsNullOrEmpty(name) && function != null)
                _vm.SetGlobalFunction(name, function);
        }

        // ============================================================
        //  热更钩子
        // ============================================================

        public void RegisterHook(string name, Action<object[]> hook)
        {
            if (string.IsNullOrEmpty(name)) return;
            if (hook == null) _hooks.Remove(name);
            else _hooks[name] = hook;
        }

        public void UnregisterHook(string name)
        {
            if (!string.IsNullOrEmpty(name)) _hooks.Remove(name);
        }

        /// <summary>
        /// 触发钩子。返回是否命中（无 Lua 运行时也能工作）。
        /// 顺序：先查 C# 注册钩子；未注册时回退到 Lua 全局函数（原版技能脚本按函数名直接调用）。
        /// </summary>
        public bool InvokeHook(string name, params object[] args)
        {
            if (string.IsNullOrEmpty(name)) return false;

            if (_hooks.TryGetValue(name, out Action<object[]> hook))
            {
                try { hook(args); return true; }
                catch (Exception ex)
                {
                    RaiseError("hook " + name + ": " + ex.Message);
                    return false;
                }
            }

            // Lua 回退：先确认全局存在（xLua 无返回值函数的 Call 结果也是 null，不能据此判断命中）
            if (IsAvailable)
            {
                try
                {
                    if (_vm.GetGlobal(name) == null) return false;
                    _vm.Call(name, args);
                    return true;
                }
                catch (Exception ex)
                {
                    RaiseError("lua hook " + name + ": " + ex.Message);
                }
            }
            return false;
        }

        public void Shutdown()
        {
            _hooks.Clear();
            (_vm as IDisposable)?.Dispose();
            _vm = null;
            OnScriptError = null;
        }

        private void RaiseError(string message)
        {
            XDebug.singleton.AddErrorLog("[Lua] ", message);
            OnScriptError?.Invoke(message);
        }
    }
}
