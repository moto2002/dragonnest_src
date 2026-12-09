using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using NewFramework.Lua;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// Lua 状态查看器（P8-8 轻量版）：Tools/DN/Dev/Lua State Viewer。
    /// ① LuaScriptService VM 状态（Play 启动后有效；编辑态显示未初始化为正常）；
    /// ② LuaTypeRegistry 绑定清单（框架 Default + 业务 Extra，静态可枚举）；
    /// ③ HotfixManager 热修补丁详情（落盘持久，编辑态即可读：状态/版本目录/version.txt）。
    /// 全只读，不碰热更流程（Apply/ResetToClean 等写操作仍走运行时链路）。
    /// </summary>
    public sealed class LuaStateViewerWindow : EditorWindow
    {
        private Vector2 _scroll;

        [MenuItem("Tools/DN/Dev/Lua State Viewer")]
        public static void Open()
        {
            var window = GetWindow<LuaStateViewerWindow>("Lua 状态");
            window.minSize = new Vector2(620f, 420f);
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新", GUILayout.Width(50))) Repaint();
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            // ① VM 状态
            EditorGUILayout.LabelField("① Lua VM（LuaScriptService）", EditorStyles.boldLabel);
            var service = LuaScriptService.singleton;
            if (service.IsAvailable)
            {
                EditorGUILayout.HelpBox("VM 已初始化: " + service.VM.GetType().Name, MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox("VM 未初始化（Play 启动 XLua 后有效；编辑态为正常初始状态）。",
                    MessageType.None);
            }

            EditorGUILayout.Space(6f);

            // ② 绑定清单
            EditorGUILayout.LabelField("② 绑定清单（LuaTypeRegistry，AllEntries）", EditorStyles.boldLabel);
            int index = 0;
            foreach (LuaTypeEntry entry in LuaTypeRegistry.AllEntries)
            {
                EditorGUILayout.LabelField("[" + index + "] " + entry.GlobalName + " → "
                    + (entry.Type != null ? entry.Type.FullName : "null"), EditorStyles.miniLabel);
                index++;
            }
            if (index == 0)
                EditorGUILayout.LabelField("（空——业务 LuaBusinessBinding 尚未注入，Play 后有效）", EditorStyles.miniLabel);

            EditorGUILayout.Space(6f);

            // ③ 热修补丁详情（落盘持久，编辑态可读）
            EditorGUILayout.LabelField("③ HotfixManager 热修补丁", EditorStyles.boldLabel);
            var hotfix = HotfixManager.singleton;
            EditorGUILayout.LabelField("状态: " + hotfix.StatusText);
            EditorGUILayout.LabelField("BaseUrl=" + (string.IsNullOrEmpty(hotfix.BaseUrl) ? "（未配置）" : hotfix.BaseUrl)
                + "  IsRunning=" + hotfix.IsRunning);
            string patchRoot = hotfix.PatchRootPath;
            EditorGUILayout.LabelField("补丁目录: " + patchRoot
                + (Directory.Exists(patchRoot) ? "（存在）" : "（不存在，从未应用过补丁）"));

            if (Directory.Exists(patchRoot))
            {
                string[] versionDirs = Directory.GetDirectories(patchRoot);
                if (versionDirs.Length > 0)
                {
                    EditorGUILayout.LabelField("已落盘版本目录 " + versionDirs.Length + " 个:", EditorStyles.miniBoldLabel);
                    foreach (string dir in versionDirs)
                    {
                        string ver = Path.GetFileName(dir);
                        int scripts = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length;
                        EditorGUILayout.LabelField("  " + ver + "（" + scripts + " 个文件）", EditorStyles.miniLabel);
                    }
                }
                string versionFile = Path.Combine(patchRoot, "version.txt");
                if (File.Exists(versionFile))
                {
                    EditorGUILayout.LabelField("version.txt: " + File.ReadAllText(versionFile).Trim(),
                        EditorStyles.wordWrappedMiniLabel);
                }
            }
            EditorGUILayout.HelpBox(
                "写操作（Apply/Restore/ResetToClean）不在本窗口——走运行时链路（Lua Hotfix_Apply / Bootstrap），避免编辑器误触。",
                MessageType.None);

            EditorGUILayout.EndScrollView();
        }
    }
}
