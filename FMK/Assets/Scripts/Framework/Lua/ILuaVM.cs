namespace NewFramework.Lua
{
    /// <summary>
    /// Lua 运行时抽象。
    ///
    /// FMK 通过抽象隔离运行时实现：当前接 xLua（<see cref="XLuaLuaVM"/>，见 docs/adr/lua-binding.md），
    /// 也可替换 tolua / MoonSharp 等其它实现，通过 <see cref="LuaScriptService.Initialize"/> 注入即可，
    /// 业务代码无需改动。
    /// </summary>
    public interface ILuaVM
    {
        bool IsAvailable { get; }

        /// <summary>执行一段脚本。</summary>
        bool DoString(string chunk, string chunkName);

        /// <summary>调用全局函数。</summary>
        object[] Call(string function, params object[] args);

        void SetGlobal(string name, object value);
        object GetGlobal(string name);

        /// <summary>
        /// 注册一个可由脚本直接调用的 C# 函数。
        /// 参数与返回值都按 object 传递（脚本侧无需知道具体类型）。
        /// </summary>
        void SetGlobalFunction(string name, System.Func<object[], object> function);

        /// <summary>
        /// 把一个 C# 类型导出为 Lua 全局（public 方法/属性/字段全部可用）。
        /// instance 为 null 时导出静态 userdata；否则导出该实例的 userdata。
        /// name 为空串/空引用 = 只注册类型（供返回值转换），不导出全局。
        /// 运行时不支持自动导出时可安全忽略。
        /// </summary>
        void SetGlobalType(string name, System.Type type, object instance = null);
    }
}
