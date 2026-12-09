#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NewFramework.Lua;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// xLua 代码生成配置（P9-2.1 选型 B）。
    ///
    /// Editor → XLua → Generate Code 时读取：
    ///   - LuaCallCSharp：生成静态 wrap（IL2CPP 下免反射，性能与裁剪安全）；
    ///   - CSharpCallLua：生成 delegate bridge（Lua function → C# 委托转换）。
    ///
    /// 数据源直接复用 <see cref="LuaTypeRegistry"/>（默认导出 + 支持类型），
    /// 运行时绑定与代码生成清单永远一致。
    /// 反射模式在 Mono/Editor 下无需本清单也能工作；清单只影响 IL2CPP 裁剪与性能。
    /// </summary>
    public static class XLuaGenConfig
    {
        [XLua.LuaCallCSharp]
        public static List<Type> LuaCallCSharpList = new List<Type>(BuildLuaCallCSharp());

        [XLua.CSharpCallLua]
        public static List<Type> CSharpCallLuaList = new List<Type>
        {
            typeof(Func<object[], object>),   // 变长参数回调（LuaBinder.ToCallback）
            typeof(Action<object[]>),         // 钩子/事件回调
            typeof(Func<object>),             // LuaTypeEntry.InstanceGetter
        };

        private static IEnumerable<Type> BuildLuaCallCSharp()
        {
            var types = new List<Type>();
            foreach (LuaTypeEntry entry in LuaTypeRegistry.Default)
            {
                if (entry?.Type != null) types.Add(entry.Type);
            }
            types.AddRange(LuaTypeRegistry.SupportTypes);

            // 导出方法签名里出现的枚举/结构：不在清单里Assignable 会失败（参数转换用）
            types.Add(typeof(NewFramework.UI.UILayer));
            types.Add(typeof(UnityEngine.Vector3));
            return types;
        }
    }
}
#endif
