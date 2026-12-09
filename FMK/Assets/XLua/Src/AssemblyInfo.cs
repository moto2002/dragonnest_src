using System.Runtime.CompilerServices;

// P6-3b asmdef 拆分：XLua 内部成员的跨程序集可见性声明。
// asmdef 的 internalsVisibleTo 字段在本工程 Unity 版本下未生效，改用标准程序集特性声明。
// - NewFramework.Lua：XLuaLuaVM 访问 LuaEnv.translator/L、ObjectTranslator.GetObject/getTypeId
// - Assembly-CSharp / Assembly-CSharp-Editor：兼容历史遗留（XLua/Gen 已并入 XLua 程序集前使用）
[assembly: InternalsVisibleTo("NewFramework.Lua")]
[assembly: InternalsVisibleTo("NewFramework.Runtime")]
[assembly: InternalsVisibleTo("Assembly-CSharp")]
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]
