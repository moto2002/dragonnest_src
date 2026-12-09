using System;
using XLua;
using LuaAPI = XLua.LuaDLL.Lua;

namespace NewFramework.Lua
{
    /// <summary>
    /// xLua（Tencent，Lua 5.3 + C# 桥）实现的 <see cref="ILuaVM"/>（选型 B，见 docs/adr/lua-binding.md 修订）。
    ///
    /// 反射模式（不依赖 Generate Code）：
    ///   - 任意 public C# 类型/对象 push 给 Lua 后自动可访问（成员经反射包装）；
    ///   - 静态成员走 CS 表（ReflectionWrap 时写入 xlua_csharp_namespace）；
    ///   - IL2CPP 下仍建议执行 XLua/Generate Code + link.xml 保底（见 docs/p9-tasks.md）。
    ///
    /// SetGlobalFunction 用原生 lua_CSFunction 包装：栈上取参 → object[]，避免
    /// 委托 ↔ Lua function 转换所需的 CSharpCallLua 代码生成，变长参数语义与 MoonSharp 版一致。
    /// </summary>
    public sealed class XLuaLuaVM : ILuaVM, IDisposable
    {
        private readonly LuaEnv _env;
        private readonly ObjectTranslator _translator;

        public XLuaLuaVM()
        {
            _env = new LuaEnv();
            _translator = _env.translator;
        }

        public bool IsAvailable => true;

        /// <summary>底层 LuaEnv（高级用法：DoString 拿多返回值、访问 CS 表等）。</summary>
        public LuaEnv Env => _env;

        /// <summary>执行一段脚本。xLua 的 LuaException 自带 "lua error + traceback"，直接上抛。</summary>
        public bool DoString(string chunk, string chunkName)
        {
            _env.DoString(chunk, string.IsNullOrEmpty(chunkName) ? "chunk" : chunkName);
            return true;
        }

        public object[] Call(string function, params object[] args)
        {
            LuaFunction fn = _env.Global.Get<LuaFunction>(function);
            if (fn == null) return null;

            try { return fn.Call(args ?? Array.Empty<object>()); }
            finally { fn.Dispose(); }
        }

        public void SetGlobal(string name, object value)
        {
            _env.Global.Set<string, object>(name, value);
        }

        public object GetGlobal(string name)
        {
            return _env.Global.Get<object>(name);
        }

        /// <summary>注册可变参数全局函数：栈取参 → object[] → Func，返回值 push 回去。</summary>
        public void SetGlobalFunction(string name, Func<object[], object> function)
        {
            if (string.IsNullOrEmpty(name) || function == null) return;

            ObjectTranslator translator = _translator;
            IntPtr envL = _env.L;

            XLua.LuaDLL.lua_CSFunction wrapper = L =>
            {
                try
                {
                    int top = LuaAPI.lua_gettop(L);
                    var args = new object[top];
                    for (int i = 1; i <= top; i++) args[i - 1] = translator.GetObject(L, i);

                    object result = function(args);
                    if (result != null) translator.PushAny(L, result);
                    return 1;
                }
                catch (Exception ex)
                {
                    return LuaAPI.luaL_error(L, ex.Message);
                }
            };

            _translator.Push(envL, wrapper);        // LuaCSFunction → stdcall cfunction（native 侧经 StaticCSFunctionWraper 调回）
            LuaAPI.xlua_setglobal(envL, name);
        }

        public void SetGlobalType(string name, Type type, object instance = null)
        {
            if (type == null) return;

            // 反射模式无需注册：任意 public 类型自动可用。name 为空 = 只声明可见性，no-op
            if (string.IsNullOrEmpty(name)) return;

            if (instance != null)
            {
                // 实例导出：单例服务，Lua 用 UIMgr:Open(...) 冒号调用
                _env.Global.Set<string, object>(name, instance);
                return;
            }

            // 静态导出：先触发该类型反射包装（静态成员表同时写入 CS 表），再把类型表设为全局
            IntPtr envL = _env.L;
            int oldTop = LuaAPI.lua_gettop(envL);
            bool first;
            _translator.getTypeId(envL, type, out first);
            Utils.LoadCSTable(envL, type);          // push 类型静态成员表（未包装时为 nil）
            LuaAPI.xlua_setglobal(envL, name);
            LuaAPI.lua_settop(envL, oldTop);
        }

        public void Dispose()
        {
            _env.Dispose();
        }
    }
}
