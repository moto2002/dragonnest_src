#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using NewFramework.Version;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// 一键构建测试用 manifest.assetbundle。
    ///
    /// 两个入口：
    ///   Tools → Build Test Manifest Bundle        ：JSON 版（开发期降级分支用）
    ///   Tools → Build Real Manifest Bundle (XML)  ：原版真格式（16B MD5 头 + XML，走 B4 正式链路）
    ///
    /// 产物都写到 FMK/Assets/StreamingAssets/manifest.{version}.assetbundle，
    /// 里面装一个 TextAsset "manifest"；Bootstrap 用 file:// 协议读取，模拟原版链路。
    /// </summary>
    public static class ManifestBuilder
    {
        private const string StreamingAssetsPath = "Assets/StreamingAssets";
        // P9-1.4：server 版本需高于 buildin（1.0.0）才能触发"有更新"分支 → 确认弹窗
        private const string TestVersion = "1.0.1";

        // ============================================================
        //  JSON 版（旧入口，保留用于对比）
        // ============================================================

        [MenuItem("Tools/Build Test Manifest Bundle")]
        public static void BuildManifest()
        {
            string json = BuildMockManifestJson(TestVersion);
            byte[] content = Encoding.UTF8.GetBytes(json);

            string built = BuildManifestAssetBundle(content, TestVersion);
            if (built != null)
            {
                Debug.Log($"[ManifestBuilder] JSON content preview ({json.Length} chars):");
                Debug.Log(json);
            }
        }

        // ============================================================
        //  原版真格式：16 字节 MD5 头 + XmlSerializer XML
        // ============================================================

        [MenuItem("Tools/Build Real Manifest Bundle (XML+MD5)")]
        public static void BuildRealManifest()
        {
            var data = XVersionData.Convert2Version(TestVersion);
            if (data == null)
            {
                Debug.LogError("[ManifestBuilder] 非法 TestVersion: " + TestVersion);
                return;
            }

            data.MD5_Size = 1048576; // 原版默认：缓存判断只看前 1MB
            data.Target_Platform = NewFramework.Version.BuildTarget.Unknown; // 编辑器测试不做平台校验

            // core_main 用真实 AssetBundle（内含 TextAsset "core_main"），
            // 直接写到 runtime 的 update 目录，模拟"已下载"；供 B5 ResourceLoad 验证。
            string corePath = BuildRealResourceBundle("core_main", "B5 hello from core_main");
            if (corePath == null) return;

            byte[] coreBytes = File.ReadAllBytes(corePath);
            string coreMd5;
            using (var h = MD5.Create())
                coreMd5 = BitConverter.ToString(h.ComputeHash(coreBytes)).Replace("-", "").ToLowerInvariant();

            AddBundle(data, "core_main", coreMd5, (ulong)coreBytes.Length, AssetLevel.Memory, "TextAsset");
            // P9-1.4：ui_atlas + audio_bgm + lua + shader 合计 10MB（10,485,760），确认弹窗/下载进度验收用
            AddMockBundle(data, "ui_atlas_01", 'b', 4194304, AssetLevel.Disk);
            AddMockBundle(data, "audio_bgm", 'c', 6184960, AssetLevel.Disk);
            AddMockBundle(data, "lua_main", 'd', 81920, AssetLevel.Memory);
            AddMockBundle(data, "shader_standard", 'e', 24576, AssetLevel.Disk);

            byte[] xml = data.ToXmlBytes();

            byte[] md5;
            using (var h = MD5.Create()) md5 = h.ComputeHash(xml);

            // [0,16) = MD5 原始字节；[16,end) = XML
            byte[] content = new byte[16 + xml.Length];
            Buffer.BlockCopy(md5, 0, content, 0, 16);
            Buffer.BlockCopy(xml, 0, content, 16, xml.Length);

            string built = BuildManifestAssetBundle(content, TestVersion);
            if (built != null)
                Debug.Log($"[ManifestBuilder] XML {xml.Length} bytes + 16B MD5 header → {built}");
        }

        [MenuItem("Tools/Clean StreamingAssets Manifest")]
        public static void CleanManifest()
        {
            string destPath = Path.Combine(StreamingAssetsPath, $"manifest.{TestVersion}.assetbundle");
            if (File.Exists(destPath))
            {
                File.Delete(destPath);
                AssetDatabase.Refresh();
                Debug.Log($"[ManifestBuilder] ✅ Deleted {destPath}");
            }
            else
            {
                Debug.Log("[ManifestBuilder] Nothing to clean");
            }
        }

        // ============================================================
        //  P9-1.1：Preload 整包 fixture
        // ============================================================

        /// <summary>
        /// 构建 Preload 压缩包 fixture：把真实资源 bundle（core_main）打成
        /// StreamingAssets/Preload/main.zip + main.zip.md5 边车。
        /// 运行时 XUpdater.Prepare 阶段首启解压到 persistentDataPath/update/，
        /// 之后 DownLoadPrepare 的 IsBundleCached 直接命中，跳过下载。
        /// </summary>
        [MenuItem("Tools/Build Compressed Bundle Fixture")]
        public static void BuildPreloadFixture()
        {
            // 1) 复用已有 core_main.assetbundle（与 manifest 里登记的 MD5 同源）；
            //    不存在才重建（重建会改变 MD5，需重新 Build Real Manifest Bundle 对齐）
            string updateDir = Path.Combine(Application.persistentDataPath, "update");
            string corePath = Path.Combine(updateDir, "core_main.assetbundle");
            if (!File.Exists(corePath))
            {
                corePath = BuildRealResourceBundle("core_main", "B5 hello from core_main");
                if (corePath == null) return;
            }

            // 2) 打标准 zip（容器公开规范，数据段 deflate，与原版 DeflateStream 一致）
            string preloadDir = Path.Combine(StreamingAssetsPath, "Preload");
            Directory.CreateDirectory(preloadDir);
            string zipPath = Path.Combine(preloadDir, "main.zip");

            using (var fs = new FileStream(zipPath, FileMode.Create))
            using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                // netstandard2.1 无 ZipFileExtensions.CreateEntryFromFile，手写条目复制
                System.IO.Compression.ZipArchiveEntry entry = zip.CreateEntry("core_main.assetbundle");
                using (var entryStream = entry.Open())
                {
                    byte[] coreBytes = File.ReadAllBytes(corePath);
                    entryStream.Write(coreBytes, 0, coreBytes.Length);
                }
            }

            // 3) md5 边车（32 位小写 hex，无换行）
            byte[] zipBytes = File.ReadAllBytes(zipPath);
            string md5;
            using (var h = MD5.Create())
                md5 = BitConverter.ToString(h.ComputeHash(zipBytes)).Replace("-", "").ToLowerInvariant();
            File.WriteAllText(zipPath + ".md5", md5);

            AssetDatabase.Refresh();
            Debug.Log($"[ManifestBuilder] ✅ Preload fixture → {zipPath} ({zipBytes.Length} bytes) md5={md5}");
        }

        [MenuItem("Tools/Clean Compressed Bundle Fixture")]
        public static void CleanPreloadFixture()
        {
            string preloadDir = Path.Combine(StreamingAssetsPath, "Preload");
            if (!Directory.Exists(preloadDir))
            {
                Debug.Log("[ManifestBuilder] No Preload fixture");
                return;
            }
            Directory.Delete(preloadDir, true);
            File.Delete(preloadDir + ".meta");
            AssetDatabase.Refresh();
            Debug.Log("[ManifestBuilder] ✅ Cleaned Preload fixture");
        }

        // ============================================================
        //  公共打包流程
        // ============================================================

        /// <summary>把 content 打成 TextAsset("manifest") 的 AssetBundle，并复制到 StreamingAssets。返回产物路径。</summary>
        private static string BuildManifestAssetBundle(byte[] content, string version)
        {
            // 1) 确保存放目录存在
            if (!Directory.Exists(StreamingAssetsPath))
                Directory.CreateDirectory(StreamingAssetsPath);

            // 2) 临时目录（存放要打包的 TextAsset）
            string tempDir = "Assets/_TempManifestBuild";
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
            Directory.CreateDirectory(tempDir);

            string tempTextPath = Path.Combine(tempDir, "manifest.bytes");
            File.WriteAllBytes(tempTextPath, content);

            // 3) Unity 导入为 TextAsset（.bytes 保留原始二进制，TextAsset.bytes 可原样取回）
            AssetDatabase.ImportAsset(tempTextPath, ImportAssetOptions.ForceUpdate);
            var textAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(tempTextPath);
            if (textAsset == null)
            {
                Debug.LogError("[ManifestBuilder] Failed to import manifest.bytes");
                return null;
            }

            // 4) 设置 AssetBundle Name = "manifest.{version}"
            var importer = AssetImporter.GetAtPath(tempTextPath);
            importer.assetBundleName = $"manifest.{version}";
            importer.assetBundleVariant = string.Empty;
            importer.SaveAndReimport();

            // 5) 构建 AssetBundle
            string buildOutput = Path.Combine(Path.GetTempPath(), "NFW_ABTest");
            if (Directory.Exists(buildOutput)) Directory.Delete(buildOutput, true);
            Directory.CreateDirectory(buildOutput);

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = $"manifest.{version}",
                    assetNames = new[] { tempTextPath }
                }
            };

            UnityEditor.BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            BuildAssetBundleOptions options = BuildAssetBundleOptions.None;

            string manifestBundlePath;
            try
            {
                var result = BuildPipeline.BuildAssetBundles(buildOutput, builds, options, target);
                if (result == null)
                {
                    Debug.LogError("[ManifestBuilder] BuildAssetBundles returned null");
                    return null;
                }

                manifestBundlePath = Path.Combine(buildOutput, $"manifest.{version}");
                if (!File.Exists(manifestBundlePath))
                    manifestBundlePath = Path.Combine(buildOutput, $"manifest.{version}.assetbundle");

                if (!File.Exists(manifestBundlePath))
                {
                    Debug.LogError("[ManifestBuilder] Build succeeded but bundle file not found at: " + manifestBundlePath);
                    var dir = new DirectoryInfo(buildOutput);
                    foreach (var f in dir.GetFiles()) Debug.Log("  output file: " + f.Name);
                    return null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[ManifestBuilder] BuildAssetBundles exception: " + ex.Message);
                return null;
            }

            // 6) 复制到 StreamingAssets
            string destPath = Path.Combine(StreamingAssetsPath, $"manifest.{version}.assetbundle");
            File.Copy(manifestBundlePath, destPath, true);

            // 7) 清理临时目录（连同 Unity 生成的 .meta，避免残留空目录）
            Directory.Delete(tempDir, true);
            string tempMeta = tempDir + ".meta";
            if (File.Exists(tempMeta)) File.Delete(tempMeta);
            AssetDatabase.Refresh();

            Debug.Log($"[ManifestBuilder] ✅ Built manifest bundle → {destPath}");
            return destPath;
        }

        private static void AddBundle(XVersionData data, string name, string md5, ulong size, AssetLevel level, string resType)
        {
            var bd = new XBundleData
            {
                Name = name,
                MD5 = md5,
                Size = size,
                Level = (int)level,
            };
            data.Bundles[NewFramework.Core.HashUtil.Hash(name)] = bd;

            // 原版 DownLoadPrepare 只遍历 Res[]，所以每个待更新 bundle 都要在 Res 里出现。
            // 资源名 = location 最后一段，必须与 bundle 内 asset 名一致。
            data.Res.Add(new XResPackage
            {
                location = "Assets/Res/" + name,
                bundle = name,
                type = resType,
                rtype = 1,
            });
        }

        private static void AddMockBundle(XVersionData data, string name, char md5Char, ulong size, AssetLevel level)
        {
            AddBundle(data, name, new string(md5Char, 32), size, level, "GameObject");
        }

        /// <summary>
        /// 构建一个真实 AssetBundle（内含名为 name 的 TextAsset），
        /// 复制到 persistentDataPath/update/{name}.assetbundle（模拟已下载），返回该文件路径。
        /// </summary>
        private static string BuildRealResourceBundle(string name, string text)
        {
            string tempDir = "Assets/_TempResBuild";
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            Directory.CreateDirectory(tempDir);

            string assetPath = tempDir + "/" + name + ".txt";
            File.WriteAllText(assetPath, text);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(assetPath);
            if (importer == null)
            {
                Debug.LogError("[ManifestBuilder] 资源导入失败: " + assetPath);
                return null;
            }
            importer.assetBundleName = name;
            importer.assetBundleVariant = string.Empty;
            importer.SaveAndReimport();

            string buildOutput = Path.Combine(Path.GetTempPath(), "NFW_ResTest");
            if (Directory.Exists(buildOutput)) Directory.Delete(buildOutput, true);
            Directory.CreateDirectory(buildOutput);

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = name,
                    assetNames = new[] { assetPath }
                }
            };

            try
            {
                var result = BuildPipeline.BuildAssetBundles(
                    buildOutput, builds, BuildAssetBundleOptions.None, EditorUserBuildSettings.activeBuildTarget);
                if (result == null)
                {
                    Debug.LogError("[ManifestBuilder] 资源 bundle 构建失败");
                    return null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[ManifestBuilder] 资源 bundle 构建异常: " + ex.Message);
                return null;
            }

            string built = Path.Combine(buildOutput, name);
            if (!File.Exists(built)) built = Path.Combine(buildOutput, name + ".assetbundle");
            if (!File.Exists(built))
            {
                Debug.LogError("[ManifestBuilder] 找不到构建产物: " + name);
                return null;
            }

            string updateDir = Path.Combine(Application.persistentDataPath, "update");
            if (!Directory.Exists(updateDir)) Directory.CreateDirectory(updateDir);
            string dest = Path.Combine(updateDir, name + ".assetbundle");
            File.Copy(built, dest, true);

            Directory.Delete(tempDir, true);
            string tempMeta = tempDir + ".meta";
            if (File.Exists(tempMeta)) File.Delete(tempMeta);
            AssetDatabase.Refresh();

            Debug.Log($"[ManifestBuilder] ✅ Real resource bundle {name} → {dest} ({new FileInfo(dest).Length} bytes)");
            return dest;
        }

        /// <summary>
        /// 生成 mock manifest JSON（带 name/md5/size/level 四字段）。
        /// </summary>
        private static string BuildMockManifestJson(string version)
        {
            return "{" +
                "\"version\": \"" + version + "\"," +
                "\"bundles\": [" +
                    "{ \"name\": \"core_main\", \"md5\": \"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\", \"size\": 102400, \"level\": \"memory\" }," +
                    "{ \"name\": \"ui_atlas_01\", \"md5\": \"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\", \"size\": 4194304, \"level\": \"disk\" }," +
                    "{ \"name\": \"audio_bgm\", \"md5\": \"cccccccccccccccccccccccccccccccc\", \"size\": 6184960, \"level\": \"disk\" }," +
                    "{ \"name\": \"lua_main\", \"md5\": \"dddddddddddddddddddddddddddddddd\", \"size\": 81920, \"level\": \"memory\", \"deps\": [\"core_main\"] }," +
                    "{ \"name\": \"shader_standard\", \"md5\": \"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee\", \"size\": 24576, \"level\": \"disk\" }" +
                "]" +
            "}";
        }
    }
}
#endif
