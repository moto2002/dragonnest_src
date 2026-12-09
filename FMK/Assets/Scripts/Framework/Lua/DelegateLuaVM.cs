using System;

namespace NewFramework.Lua
{
    /// <summary>
    /// 委托驱动的轻量 LuaVM：不依赖 native 运行时，把四个原语转发给委托。
    /// 用途：
    ///   1. 未接入真实 Lua 前，用 C# 委托模拟脚本行为（联调/单测）；
    ///   2. 作为接入 xLua/tolua 的适配样板。
    /// </summary>
    public sealed class DelegateLuaVM : ILuaVM
    {
        public Func<string, string, bool> DoStringImpl;
        public Func<string, object[], object[]> CallImpl;
        public Action<string, object> SetGlobalImpl;
        public Func<string, object> GetGlobalImpl;
        public Action<string, Func<object[], object>> SetGlobalFunctionImpl;

        public bool Available = true;

        public bool IsAvailable => Available;

        public bool DoString(string chunk, string chunkName)
            => DoStringImpl != null && DoStringImpl(chunk, chunkName);

        public object[] Call(string function, params object[] args)
            => CallImpl != null ? CallImpl(function, args) : null;

        public void SetGlobal(string name, object value) => SetGlobalImpl?.Invoke(name, value);

        public object GetGlobal(string name) => GetGlobalImpl != null ? GetGlobalImpl(name) : null;

        public void SetGlobalFunction(string name, Func<object[], object> function)
            => SetGlobalFunctionImpl?.Invoke(name, function);

        public void SetGlobalType(string name, Type type, object instance) { /* 委托 VM 不支持自动导出 */ }
    }
}
