using System;
using UnityEngine;
using NewFramework.AssetBundle;
using NewFramework.Core;
using NewFramework.UI;

namespace NewFramework.Lua
{
    /// <summary>
    /// Lua 面板生命周期桥接（原版 LuaUIManager 的 Load/Hide/GetDlgObj/IDDestroy 等价实现，P9-2.3）。
    ///
    ///   Lua_LoadUI(name[, layer])   → bool          加载面板并打开：已存在则复用实例（不重复实例化）；
    ///                                                 未注册 Prefab 走资源层加载并注册到 UIMgr
    ///   Lua_HideUI(name)            → bool          隐藏（不销毁，再次 Load 复用恢复）
    ///   Lua_DestroyUI(name)         → bool          真销毁实例并从 UIMgr 反注册
    ///   Lua_GetUI(name)             → GameObject    取实例根节点（未加载返回 nil）
    ///
    /// name 与 UIMgr 的 prefabKey / 资源层 location 一致，例如 "UI/ShopWindow"。
    /// </summary>
    public static class LuaUIManager
    {
        /// <summary>把面板生命周期函数注册到 Lua 全局表。需在 Lua 运行时初始化之后调用。</summary>
        public static void Register(LuaScriptService lua)
        {
            if (lua == null) return;

            lua.SetGlobalFunction("Lua_LoadUI", args =>
            {
                string name = Arg(args, 0);
                UILayer layer = UILayer.Window;
                if (!string.IsNullOrEmpty(Arg(args, 1))) Enum.TryParse(Arg(args, 1), true, out layer);
                return Load(name, layer);
            });

            lua.SetGlobalFunction("Lua_HideUI", args => Hide(Arg(args, 0)));

            lua.SetGlobalFunction("Lua_DestroyUI", args => Destroy(Arg(args, 0)));

            lua.SetGlobalFunction("Lua_GetUI", args => Get(Arg(args, 0)));
        }

        /// <summary>加载并打开面板。同名字面板重复 Load 复用同一实例，不重复实例化。</summary>
        public static bool Load(string name, UILayer layer = UILayer.Window)
        {
            if (string.IsNullOrEmpty(name)) return false;

            // 已加载 → 复用实例并恢复可见（不重复实例化）
            if (UIMgr.singleton.GetInstance(name) != null)
                return UIMgr.singleton.Open(name, layer) != null;

            // 未注册 Prefab → 走资源层加载，再注册到 UIMgr
            // GetData：热更 bundle 优先；bundle 不存在/未就绪时回退 Resources 全路径
            //（GetData 内部的 Resources 回退会剥掉 "UI/" 前缀，因此这里补一次全路径）
            GameObject prefab = XResourceLoaderMgr.GetData<GameObject>(name);
            if (prefab == null) prefab = Resources.Load<GameObject>(name);
            if (prefab == null) prefab = UIMgr.singleton.GetRegisteredPrefab(name);
            if (prefab == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] Lua_LoadUI Prefab 加载失败: ", name);
                return false;
            }

            UIMgr.singleton.RegisterPrefab(name, prefab);
            return UIMgr.singleton.Open(name, layer) != null;
        }

        /// <summary>隐藏面板（不销毁，实例保留，可再次 Load/Show 恢复）。对应原版 Hide。</summary>
        public static bool Hide(string name)
        {
            if (!UIMgr.singleton.IsOpen(name)) return false;

            UIMgr.singleton.Close(name);
            return true;
        }

        /// <summary>真销毁面板实例并从 UIMgr 反注册。对应原版 IDDestroy。</summary>
        public static bool Destroy(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return UIMgr.singleton.DestroyWindow(name);
        }

        /// <summary>获取面板实例根节点；未加载返回 null。对应原版 GetDlgObj。</summary>
        public static GameObject Get(string name)
        {
            return string.IsNullOrEmpty(name) ? null : UIMgr.singleton.GetInstance(name);
        }

        private static string Arg(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return string.Empty;
            return args[index] as string ?? args[index].ToString();
        }
    }
}
