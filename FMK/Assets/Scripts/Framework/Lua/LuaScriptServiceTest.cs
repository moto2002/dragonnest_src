using System.Collections.Generic;
using NewFramework.Core;

namespace NewFramework.Lua
{
    /// <summary>
    /// P9-4.83 LuaScriptService 自测（注入 FakeLuaVM，不依赖真实 xLua、完全确定）。
    /// 覆盖：C# 钩子注册/注销/参数透传、Lua 全局函数回退、C# 钩子优先级、
    ///       缺失钩子安全返回、DoString/Call/SetGlobal/GetGlobal、Shutdown 清理。
    ///
    /// 注意：测试会临时替换单例的 VM，结束时恢复原运行时（Play 下是 xLua），
    /// 不调用原 VM 的 Shutdown，避免影响正在运行的游戏。
    /// 调用：NewFramework.Lua.LuaScriptServiceTest.RunAll()
    /// </summary>
    public static class LuaScriptServiceTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        /// <summary>可控的假 Lua 运行时：只实现测试需要的行为。</summary>
        private sealed class FakeLuaVM : ILuaVM
        {
            public readonly Dictionary<string, object> Globals = new Dictionary<string, object>();
            public readonly Dictionary<string, object[]> Calls = new Dictionary<string, object[]>();
            public readonly List<string> GlobalFunctions = new List<string>();
            public int CallCount;
            public bool Available = true;

            public bool IsAvailable => this.Available;

            public bool DoString(string chunk, string chunkName) => true;

            public object[] Call(string function, params object[] args)
            {
                if (!this.Globals.ContainsKey(function)) return null;
                this.CallCount++;
                this.Calls[function] = args;
                // 与 xLua 一致：无返回值函数的 Call 结果也是 null
                return null;
            }

            public void SetGlobal(string name, object value) => this.Globals[name] = value;

            public object GetGlobal(string name) => this.Globals.TryGetValue(name, out object v) ? v : null;

            public void SetGlobalFunction(string name, System.Func<object[], object> function)
                => this.GlobalFunctions.Add(name);

            public void SetGlobalType(string name, System.Type type, object instance = null) { }
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            LuaScriptService svc = LuaScriptService.singleton;
            ILuaVM original = svc.VM;
            try
            {
                TestCSharpHooks(svc);
                var fake = new FakeLuaVM();
                TestLuaFallback(svc, fake);
                TestPrecedence(svc, fake);
                TestHookOverwrite(svc);
                TestMissingHook(svc);
                TestScriptExec(svc, fake);
                TestSetGlobalFunction(svc, fake);
                TestUnavailableVm(svc);
                TestShutdown(svc);
            }
            finally
            {
                // 还原游戏运行时（若原本未接入则保持 null）
                svc.Initialize(original);
            }

            bool ok = _pass == _total;
            string summary = "[P9-4.83] LuaScriptService 测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-4.83] 失败: " + _failures[i]);
            return summary;
        }

        /// <summary>C# 钩子：注册、参数透传、注销、空名安全。</summary>
        private static void TestCSharpHooks(LuaScriptService svc)
        {
            object[] captured = null;
            svc.RegisterHook("t_csharp_hook", args => captured = args);

            Check(svc.InvokeHook("t_csharp_hook", 1, "x"), "C# 钩子：命中");
            Check(captured != null && captured.Length == 2
                  && object.Equals(captured[0], 1) && object.Equals(captured[1], "x"),
                  "C# 钩子：参数透传");

            svc.UnregisterHook("t_csharp_hook");
            Check(!svc.InvokeHook("t_csharp_hook", 1), "C# 钩子：注销后未命中");
            Check(!svc.InvokeHook(null), "InvokeHook：空名返回 false");

            svc.RegisterHook("t_csharp_hook", null);
            Check(!svc.InvokeHook("t_csharp_hook"), "C# 钩子：传 null 可注销");
        }

        /// <summary>无 C# 钩子时回退到 Lua 全局函数。</summary>
        private static void TestLuaFallback(LuaScriptService svc, FakeLuaVM fake)
        {
            fake.Globals["t_lua_hook"] = new object();
            svc.Initialize(fake);

            Check(svc.IsAvailable, "Lua：注入 fake VM 后可用");
            Check(svc.InvokeHook("t_lua_hook", 7, "a"), "Lua 回退：全局函数命中");
            Check(fake.Calls.ContainsKey("t_lua_hook")
                  && fake.Calls["t_lua_hook"].Length == 2
                  && object.Equals(fake.Calls["t_lua_hook"][0], 7)
                  && object.Equals(fake.Calls["t_lua_hook"][1], "a"),
                  "Lua 回退：参数透传");
        }

        /// <summary>C# 钩子优先于 Lua 全局函数。</summary>
        private static void TestPrecedence(LuaScriptService svc, FakeLuaVM fake)
        {
            int before = fake.CallCount;
            int csharp = 0;
            svc.RegisterHook("t_lua_hook", args => csharp++);

            Check(svc.InvokeHook("t_lua_hook"), "优先级：C# 钩子命中");
            Check(csharp == 1 && fake.CallCount == before, "优先级：C# 钩子优先，未调用 Lua");

            svc.UnregisterHook("t_lua_hook");
            Check(svc.InvokeHook("t_lua_hook"), "优先级：注销后回退 Lua");
            Check(fake.CallCount == before + 1, "优先级：回退确实调用 Lua");
        }

        /// <summary>Lua 全局函数不存在时静默返回 false。</summary>
        private static void TestMissingHook(LuaScriptService svc)
        {
            Check(!svc.InvokeHook("t_missing_hook_xyz", 1), "Lua 回退：函数不存在返回 false");
        }

        /// <summary>同名钩子重复注册：后注册覆盖先注册。</summary>
        private static void TestHookOverwrite(LuaScriptService svc)
        {
            int first = 0;
            int second = 0;
            svc.RegisterHook("t_overwrite_hook", args => first++);
            svc.RegisterHook("t_overwrite_hook", args => second++);

            Check(svc.HookCount >= 1, "钩子覆盖：HookCount 已记录");
            Check(svc.InvokeHook("t_overwrite_hook"), "钩子覆盖：命中");
            Check(first == 0 && second == 1, "钩子覆盖：后注册的实现生效");

            svc.UnregisterHook("t_overwrite_hook");
        }

        /// <summary>SetGlobalFunction 转发到 VM（未接入时安全忽略）。</summary>
        private static void TestSetGlobalFunction(LuaScriptService svc, FakeLuaVM fake)
        {
            svc.SetGlobalFunction("t_global_fn", args => null);
            Check(fake.GlobalFunctions.Contains("t_global_fn"), "SetGlobalFunction：已转发到 VM");
        }

        /// <summary>VM 不可用：DoString/Call/InvokeHook 安全失败，不抛异常。</summary>
        private static void TestUnavailableVm(LuaScriptService svc)
        {
            var unavailable = new FakeLuaVM { Available = false };
            svc.Initialize(unavailable);

            Check(!svc.IsAvailable, "不可用：IsAvailable=false");
            Check(!svc.DoString("return 1", "t_unavailable"), "不可用：DoString 返回 false");
            Check(svc.Call("t_any") == null, "不可用：Call 返回 null");
            Check(!svc.InvokeHook("t_any"), "不可用：InvokeHook 返回 false");
        }

        /// <summary>脚本执行与全局变量读写。</summary>
        private static void TestScriptExec(LuaScriptService svc, FakeLuaVM fake)
        {
            Check(svc.DoString("return 1", "test_chunk"), "DoString：执行成功（fake）");
            svc.SetGlobal("t_global", 42);
            Check(object.Equals(svc.GetGlobal("t_global"), 42), "SetGlobal/GetGlobal：读写一致");
            Check(object.Equals(fake.GetGlobal("t_global"), 42), "SetGlobal：确实写入 VM");
            Check(svc.Call("t_no_such_function") == null, "Call：不存在的函数返回 null");
        }

        /// <summary>Shutdown 清空钩子与运行时。</summary>
        private static void TestShutdown(LuaScriptService svc)
        {
            svc.RegisterHook("t_after_shutdown", args => { });
            svc.Shutdown();

            Check(!svc.IsAvailable, "Shutdown：运行时已清空");
            Check(svc.HookCount == 0, "Shutdown：钩子已清空");
            Check(!svc.InvokeHook("t_after_shutdown"), "Shutdown：钩子不再触发");
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-4.83] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-4.83] FAIL " + label);
            }
        }
    }
}
