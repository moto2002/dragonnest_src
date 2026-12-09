using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.Core;
using NewFramework.UI;

namespace NewFramework.Lua
{
    /// <summary>
    /// Lua ↔ UI 的最小桥接层（原版 XLua UI 绑定的精简版）。
    ///
    /// 只暴露脚本真正需要的原子能力，避免把整个 UGUI 反射给 Lua：
    ///   UI_IsOpen(prefabKey)            → bool
    ///   UI_Close(prefabKey)             → nil
    ///   UI_SetText(prefabKey, path, s)  → nil
    ///   UI_Log(message)                 → nil
    ///
    /// prefabKey 与 UIMgr 中注册的 key 一致，例如 "UI/MainWindow"；
    /// path 为窗口根节点下的相对路径，例如 "TopBar/NameText"。
    /// </summary>
    public static class LuaUIBridge
    {
        /// <summary>把 C# 函数注册到 Lua 全局表。需在 Lua 运行时初始化之后调用。</summary>
        public static void Register(LuaScriptService lua)
        {
            if (lua == null) return;

            lua.SetGlobalFunction("UI_IsOpen", args =>
            {
                string key = Arg(args, 0);
                return !string.IsNullOrEmpty(key) && UIMgr.singleton.IsOpen(key);
            });

            lua.SetGlobalFunction("UI_Open", args =>
            {
                string key = Arg(args, 0);
                string layerName = Arg(args, 1);

                UILayer layer = UILayer.Window;
                if (!string.IsNullOrEmpty(layerName)) Enum.TryParse(layerName, true, out layer);

                return UIMgr.singleton.Open(key, layer) != null;
            });

            lua.SetGlobalFunction("UI_Close", args =>
            {
                string key = Arg(args, 0);
                if (!string.IsNullOrEmpty(key)) UIMgr.singleton.Close(key);
                return null;
            });

            lua.SetGlobalFunction("UI_SetText", args =>
            {
                SetText(Arg(args, 0), Arg(args, 1), Arg(args, 2));
                return null;
            });

            lua.SetGlobalFunction("UI_GetText", args =>
            {
                return GetText(Arg(args, 0), Arg(args, 1));
            });

            lua.SetGlobalFunction("UI_BindButton", args =>
            {
                return BindButton(Arg(args, 0), Arg(args, 1), Arg(args, 2));
            });

            lua.SetGlobalFunction("UI_SetActive", args =>
            {
                return SetActive(Arg(args, 0), Arg(args, 1), ArgBool(args, 2));
            });

            lua.SetGlobalFunction("UI_Log", args =>
            {
                XDebug.singleton.AddLog("[LuaUI] ", Arg(args, 0));
                return null;
            });
        }

        /// <summary>读取窗口内某个 Text 的文本；找不到返回空串。</summary>
        public static string GetText(string prefabKey, string path)
        {
            Text label = FindText(prefabKey, path);
            return label != null ? label.text : string.Empty;
        }

        /// <summary>把按钮点击绑定到 Lua 全局函数，回调参数为 (prefabKey, path)。</summary>
        public static bool BindButton(string prefabKey, string path, string luaFunction)
        {
            if (string.IsNullOrEmpty(luaFunction))
            {
                XDebug.singleton.AddWarningLog("[LuaUI] UI_BindButton 缺少 Lua 函数名");
                return false;
            }

            GameObject instance = UIMgr.singleton.GetInstance(prefabKey);
            if (instance == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] UI_BindButton 窗口未打开: ", prefabKey);
                return false;
            }

            Transform target = instance.transform.Find(path);
            Button button = target != null ? target.GetComponent<Button>() : null;
            if (button == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] UI_BindButton 找不到 Button: ", prefabKey, "/", path);
                return false;
            }

            LuaButtonBinding binding = button.GetComponent<LuaButtonBinding>();
            if (binding == null) binding = button.gameObject.AddComponent<LuaButtonBinding>();
            binding.Bind(button, prefabKey, path, luaFunction);
            return true;
        }

        /// <summary>设置窗口内某个 Text 的文本；找不到时只告警，不影响脚本执行。</summary>
        public static bool SetText(string prefabKey, string path, string text)
        {
            Text label = FindText(prefabKey, path);
            if (label == null) return false;

            label.text = text ?? string.Empty;
            return true;
        }

        /// <summary>显示/隐藏窗口内某个节点。</summary>
        public static bool SetActive(string prefabKey, string path, bool visible)
        {
            if (string.IsNullOrEmpty(prefabKey) || string.IsNullOrEmpty(path)) return false;

            GameObject instance = UIMgr.singleton.GetInstance(prefabKey);
            if (instance == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] UI_SetActive 窗口未打开: ", prefabKey);
                return false;
            }

            Transform target = instance.transform.Find(path);
            if (target == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] UI_SetActive 找不到节点: ", prefabKey, "/", path);
                return false;
            }

            target.gameObject.SetActive(visible);
            return true;
        }

        private static Text FindText(string prefabKey, string path)
        {
            if (string.IsNullOrEmpty(prefabKey) || string.IsNullOrEmpty(path)) return null;

            GameObject instance = UIMgr.singleton.GetInstance(prefabKey);
            if (instance == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] 窗口未打开: ", prefabKey);
                return null;
            }

            Transform target = instance.transform.Find(path);
            Text label = target != null ? target.GetComponent<Text>() : null;
            if (label == null)
            {
                XDebug.singleton.AddWarningLog("[LuaUI] 找不到 Text: ", prefabKey, "/", path);
            }
            return label;
        }

        private static string Arg(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return string.Empty;
            return args[index] as string ?? args[index].ToString();
        }

        private static bool ArgBool(object[] args, int index)
        {
            if (args == null || index < 0 || index >= args.Length || args[index] == null) return false;

            if (args[index] is bool) return (bool)args[index];
            return Convert.ToBoolean(args[index]);
        }
    }
}
