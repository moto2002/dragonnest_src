using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GameUI.EditorTools
{
    /// <summary>
    /// HybridCLR AOT 元数据导出：把裁剪后的 AOT dll 复制到
    /// StreamingAssets/HybridCLR/AOTDlls/&lt;平台&gt;/（.bytes）并生成 index.txt，
    /// 供运行时 HybridCLRMetaLoader 在 Assembly.Load 前补充元数据。
    /// 平台名取运行时 RuntimePlatform（Android / WindowsPlayer ...），多平台产物互不覆盖。
    ///
    /// 使用前提：已执行 HybridCLR/Generate/AOTDlls（或 Generate/All）。
    /// </summary>
    public static class HybridCLRMetaExporter
    {
        /// <summary>需要补充元数据的 AOT 程序集（与 HybridCLRSettings.patchAOTAssemblies 保持一致）。</summary>
        private static readonly string[] PatchAssemblies =
        {
            "mscorlib",
            "System",
            "System.Core",
            "UnityEngine.CoreModule",
        };

        private const string StreamingMetaRoot = "Assets/StreamingAssets/HybridCLR/AOTDlls";

        [MenuItem("Tools/HybridCLR/Export AOT Metadata to StreamingAssets")]
        public static void Export()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string srcDir = Path.Combine("HybridCLRData", "AssembliesPostIl2CppStrip", target.ToString());

            if (!Directory.Exists(srcDir))
            {
                Debug.LogError("[HybridCLR] 未找到裁剪后的 AOT dll 目录: " + srcDir +
                               "\n请先执行 HybridCLR/Generate/AOTDlls（或 Generate/All）并完成一次构建。");
                return;
            }

            string platform = ToRuntimePlatformName(target);
            string streamingMetaDir = StreamingMetaRoot + "/" + platform;
            Directory.CreateDirectory(streamingMetaDir);

            // 只保留当前平台，避免把其它平台的 AOT dll 一起打进包体
            PruneOtherPlatforms(platform);

            var exported = new List<string>();
            for (int i = 0; i < PatchAssemblies.Length; i++)
            {
                string name = PatchAssemblies[i];
                string src = Path.Combine(srcDir, name + ".dll");
                if (!File.Exists(src))
                {
                    Debug.LogWarning("[HybridCLR] 跳过不存在的 AOT dll: " + src);
                    continue;
                }

                File.Copy(src, Path.Combine(streamingMetaDir, name + ".bytes"), true);
                exported.Add(name);
            }

            if (exported.Count == 0)
            {
                Debug.LogError("[HybridCLR] 没有任何 AOT dll 被导出，请检查生成流程。");
                return;
            }

            // 不带 BOM 写入：BOM 会被运行时当成本行内容的一部分，导致首个 dll 404
            File.WriteAllText(Path.Combine(streamingMetaDir, "index.txt"),
                              string.Join("\n", exported.ToArray()), new UTF8Encoding(false));

            AssetDatabase.Refresh();
            Debug.Log("[HybridCLR] AOT 元数据已导出 " + exported.Count + " 个 → " + streamingMetaDir);
        }

        /// <summary>BuildTarget → 运行时 Application.platform 名称（与 HybridCLRMetaLoader 一致）。</summary>
        private static string ToRuntimePlatformName(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return "WindowsPlayer";
                case BuildTarget.Android:
                    return "Android";
                case BuildTarget.iOS:
                    return "IPhonePlayer";
                case BuildTarget.StandaloneOSX:
                    return "OSXPlayer";
                case BuildTarget.StandaloneLinux64:
                    return "LinuxPlayer";
                default:
                    return target.ToString();
            }
        }

        /// <summary>删除非当前平台的元数据子目录（导出按平台切换，不保留其它平台产物）。</summary>
        private static void PruneOtherPlatforms(string keep)
        {
            if (!Directory.Exists(StreamingMetaRoot)) return;

            string[] dirs = Directory.GetDirectories(StreamingMetaRoot);
            for (int i = 0; i < dirs.Length; i++)
            {
                if (Path.GetFileName(dirs[i]) == keep) continue;
                AssetDatabase.DeleteAsset(dirs[i].Replace('\\', '/'));
            }
        }
    }
}
