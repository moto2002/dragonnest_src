using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 存档/版本状态查看器（P8-7）：Tools/DN/Dev/Save &amp; Version Viewer。
    /// 存档页：XSaveService 状态（落盘路径/脏标记/条目数）+ KV 快照列表 + Reload/Save 操作；
    /// 版本页：XUpdater 热更流程状态（Play 启动后有效）+ HybridCLR AOT 元数据盘点 +
    /// HotfixManager Lua 热修补丁状态（version.txt / 补丁目录落盘状态）+ manifest 产物盘点。
    /// 只读为主，仅存档页提供 Reload/Save 两个显式操作（不改任何键值内容）。
    /// </summary>
    public sealed class SaveVersionViewerWindow : EditorWindow
    {
        private int _tab;
        private static readonly string[] Tabs = { "存档（XSaveService）", "版本与热更（XUpdater / HybridCLR / Hotfix）" };

        private Vector2 _saveScroll;
        private Vector2 _versionScroll;

        [MenuItem("Tools/DN/Dev/Save & Version Viewer")]
        public static void Open()
        {
            var window = GetWindow<SaveVersionViewerWindow>("存档与版本");
            window.minSize = new Vector2(680f, 440f);
        }

        private void OnGUI()
        {
            _tab = GUILayout.Toolbar(_tab, Tabs);
            EditorGUILayout.Space(4f);
            if (_tab == 0) DrawSaveTab();
            else DrawVersionTab();
        }

        // ============================================================
        //  存档页
        // ============================================================

        private void DrawSaveTab()
        {
            var save = XSaveService.singleton;
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("刷新", GUILayout.Width(50))) Repaint();
            if (GUILayout.Button("重载存档", GUILayout.Width(80)))
            {
                bool ok = save.Reload();
                Debug.Log("[SaveViewer] Reload: " + (ok ? "成功" : "失败"));
            }
            if (GUILayout.Button("落盘", GUILayout.Width(50)))
            {
                bool ok = save.Save();
                Debug.Log("[SaveViewer] Save: " + (ok ? "成功" : "失败"));
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4f);
            EditorGUILayout.HelpBox(
                "路径: " + save.FilePath + "\n条目 " + save.Count + " 个，脏标记: " + (save.Dirty ? "有未落盘修改" : "已落盘"),
                MessageType.Info);

            List<KeyValuePair<string, string>> snapshot = save.Store.Snapshot();
            if (snapshot.Count == 0)
            {
                EditorGUILayout.HelpBox("存档为空（无任何键值）。", MessageType.None);
                return;
            }

            EditorGUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label("键", GUILayout.MinWidth(200));
            GUILayout.Label("值", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndHorizontal();

            _saveScroll = EditorGUILayout.BeginScrollView(_saveScroll);
            foreach (var kv in snapshot)
            {
                EditorGUILayout.BeginHorizontal(GUI.skin.box);
                EditorGUILayout.LabelField(kv.Key, GUILayout.MinWidth(200));
                EditorGUILayout.LabelField(string.IsNullOrEmpty(kv.Value) ? "-" : kv.Value,
                    EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }

        // ============================================================
        //  版本与热更页
        // ============================================================

        private void DrawVersionTab()
        {
            _versionScroll = EditorGUILayout.BeginScrollView(_versionScroll);

            // ① XUpdater 热更流程状态（编辑态未启动为正常）
            EditorGUILayout.LabelField("① XUpdater 热更流程", EditorStyles.boldLabel);
            var updater = NewFramework.Version.XUpdater.singleton;
            EditorGUILayout.LabelField("Phase=" + updater.Phase + "  IsDone=" + updater.IsDone
                + "  EditorMode=" + updater.EditorMode
                + "  待下载=" + updater.UpdatePackageSize + "B  进度=" + updater.DownloadProgress.ToString("0.##"));
            if (!string.IsNullOrEmpty(updater.ErrorReason))
                EditorGUILayout.HelpBox("ErrorReason=" + updater.ErrorReason + "（失败于 " + updater.FailedPhase + "）",
                    MessageType.Error);
            if (!updater.IsDone)
                EditorGUILayout.LabelField("（Play 启动热更流程后此区为实时状态；编辑态显示初始值）",
                    EditorStyles.miniLabel);

            EditorGUILayout.Space(6f);

            // ② HybridCLR AOT 元数据盘点（StreamingAssets 静态文件）
            EditorGUILayout.LabelField("② HybridCLR AOT 元数据（StreamingAssets/HybridCLR/AOTDlls）", EditorStyles.boldLabel);
            DrawHybridClrInventory();

            EditorGUILayout.Space(6f);

            // ③ HotfixManager Lua 热修补丁状态（落盘持久，编辑态即可读）
            EditorGUILayout.LabelField("③ HotfixManager Lua 热修补丁", EditorStyles.boldLabel);
            var hotfix = NewFramework.Lua.HotfixManager.singleton;
            EditorGUILayout.LabelField("状态: " + hotfix.StatusText);
            EditorGUILayout.LabelField("BaseUrl=" + (string.IsNullOrEmpty(hotfix.BaseUrl) ? "（未配置）" : hotfix.BaseUrl)
                + "  IsRunning=" + hotfix.IsRunning);
            string patchRoot = hotfix.PatchRootPath;
            EditorGUILayout.LabelField("补丁目录: " + patchRoot
                + (Directory.Exists(patchRoot) ? "（存在）" : "（不存在，从未应用过补丁）"));
            string versionFile = Path.Combine(patchRoot, "version.txt");
            if (File.Exists(versionFile))
            {
                EditorGUILayout.LabelField("version.txt 内容: " + File.ReadAllText(versionFile).Trim(),
                    EditorStyles.wordWrappedMiniLabel);
            }

            EditorGUILayout.Space(6f);

            // ④ Bundle Manifest 产物盘点（ManifestBuilder 输出）
            EditorGUILayout.LabelField("④ Bundle Manifest（StreamingAssets 盘点）", EditorStyles.boldLabel);
            DrawStreamingInventory();

            EditorGUILayout.EndScrollView();
        }

        private static void DrawHybridClrInventory()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "HybridCLR", "AOTDlls");
            if (!Directory.Exists(root))
            {
                EditorGUILayout.LabelField("（AOTDlls 目录不存在——未执行 Tools/HybridCLR/Export AOT Metadata）",
                    EditorStyles.miniLabel);
                return;
            }
            string[] dirs = Directory.GetDirectories(root);
            if (dirs.Length == 0)
            {
                EditorGUILayout.LabelField("（无平台子目录）", EditorStyles.miniLabel);
                return;
            }
            foreach (string dir in dirs)
            {
                string platform = Path.GetFileName(dir);
                string indexFile = Path.Combine(dir, "index.txt");
                int count = 0;
                if (File.Exists(indexFile))
                    count = File.ReadAllLines(indexFile).Length;
                EditorGUILayout.LabelField(platform + ": index.txt " + (File.Exists(indexFile)
                    ? count + " 个 AOT 程序集"
                    : "缺失"), EditorStyles.miniLabel);
            }
        }

        private static void DrawStreamingInventory()
        {
            string sa = Application.streamingAssetsPath;
            string[] candidates =
            {
                Path.Combine(sa, "BundleManifest", "manifest.bytes"),
                Path.Combine(sa, "manifest.bytes"),
                Path.Combine(sa, "bundle_manifest.bytes"),
            };
            bool found = false;
            foreach (string path in candidates)
            {
                if (File.Exists(path))
                {
                    EditorGUILayout.LabelField(Path.GetFileName(path) + ": " + new FileInfo(path).Length + "B（"
                        + File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm") + "）");
                    found = true;
                }
            }
            if (!found)
                EditorGUILayout.LabelField("（StreamingAssets 下未找到 manifest 产物——未执行 ManifestBuilder）",
                    EditorStyles.miniLabel);
        }
    }
}
