using System;
using System.Collections.Generic;

namespace NewFramework.Lua
{
    /// <summary>单个导出条目：Lua 全局名 → C# 类型（public 成员全部可用）。</summary>
    public sealed class LuaTypeEntry
    {
        public string GlobalName;
        public Type Type;

        /// <summary>
        /// 导出形态：
        ///   null            → 静态导出（xLua 反射包装后取类型静态成员表，Lua 用 点号/冒号 访问静态成员）；
        ///   InstanceGetter  → 实例导出（把该对象 push 为 userdata，Lua 用 UIMgr:Open(...) 调用）。
        /// 单例服务走实例导出：静态表拿不到泛型基类上的
        /// static singleton 属性，实例导出同时屏蔽 Init/Uninit 等生命周期方法。
        /// </summary>
        public Func<object> InstanceGetter;

        public LuaTypeEntry(string globalName, Type type, Func<object> instanceGetter = null)
        {
            GlobalName = globalName;
            Type = type;
            InstanceGetter = instanceGetter;
        }
    }

    /// <summary>
    /// Lua 导出类型注册表（方案 A 核心：选 ADR 见 docs/adr/lua-binding.md）。
    ///
    /// 这里声明"哪些 C# 类型对 Lua 可见"，由 <see cref="LuaBinder"/> 统一注册；
    /// 业务侧只改本表，不碰 VM 代码。注册清单由 Editor 菜单
    /// Tools/Lua/导出绑定清单 反射生成，用于对账与文档。
    ///
    /// P6-2 反向依赖修复：本表只含框架类型；业务（GameUI）条目经
    /// <see cref="AddExtra"/>/<see cref="AddExtraTypes"/> 由业务侧（LuaBusinessBinding，
    /// RuntimeInitializeOnLoad 自注册）注入，框架不再引用业务程序集。
    /// </summary>
    public static class LuaTypeRegistry
    {
        /// <summary>
        /// 框架默认导出：日志 + UI / 场景。业务条目见 <see cref="AllEntries"/>。
        /// 顺序即注册顺序，重复全局名以后注册的为准。
        /// </summary>
        public static readonly LuaTypeEntry[] Default = new[]
        {
            new LuaTypeEntry("UIMgr",       typeof(NewFramework.UI.UIMgr),
                () => NewFramework.UI.UIMgr.singleton),
            new LuaTypeEntry("XSceneMgr",   typeof(NewFramework.Scene.XSceneMgr),
                () => NewFramework.Scene.XSceneMgr.singleton),
            new LuaTypeEntry("XDebug",      typeof(NewFramework.Core.XDebug),
                () => NewFramework.Core.XDebug.singleton),
        };

        /// <summary>业务侧注入的导出条目（组合根/平台初始化时追加）。</summary>
        private static readonly List<LuaTypeEntry> _extraEntries = new List<LuaTypeEntry>();

        /// <summary>业务侧注入的支持类型。</summary>
        private static readonly List<Type> _extraTypes = new List<Type>();

        /// <summary>追加业务导出条目（重复全局名以后注册的为准）。</summary>
        public static void AddExtra(LuaTypeEntry entry)
        {
            if (entry != null) _extraEntries.Add(entry);
        }

        /// <summary>追加业务支持类型（只声明可见性，不导出全局）。</summary>
        public static void AddExtraTypes(params Type[] types)
        {
            if (types == null) return;
            for (int i = 0; i < types.Length; i++)
            {
                if (types[i] != null) _extraTypes.Add(types[i]);
            }
        }

        /// <summary>全部导出条目（框架 Default + 业务 Extra）。</summary>
        public static IEnumerable<LuaTypeEntry> AllEntries
        {
            get
            {
                for (int i = 0; i < Default.Length; i++) yield return Default[i];
                for (int i = 0; i < _extraEntries.Count; i++) yield return _extraEntries[i];
            }
        }

        /// <summary>全部支持类型（框架 + 业务）。</summary>
        public static IEnumerable<Type> AllSupportTypes
        {
            get
            {
                for (int i = 0; i < SupportTypes.Length; i++) yield return SupportTypes[i];
                for (int i = 0; i < _extraTypes.Count; i++) yield return _extraTypes[i];
            }
        }

        /// <summary>
        /// 框架支持类型：只声明可见性，不导出全局（xLua 反射模式自动转换返回值 userdata）。
        /// 用于让导出方法的返回值（如 UIMgr:Open 返回 UIWindow 派生类）
        /// 能被 xLua 转换为 userdata。
        /// </summary>
        public static readonly Type[] SupportTypes = new[]
        {
            typeof(NewFramework.UI.UIWindow),
            typeof(NewFramework.UI.SimpleUIWindow),
            typeof(NewFramework.UI.UICheckBox),
            typeof(NewFramework.UI.UIComboBox),
            typeof(NewFramework.UI.UISlider),
            typeof(NewFramework.UI.UIProgress),
            typeof(NewFramework.UI.UITextList),
            typeof(NewFramework.UI.TweenGroup),
        };
    }
}
