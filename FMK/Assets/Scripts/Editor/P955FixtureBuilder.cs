#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using NewFramework.AssetBundle;

namespace NewFramework.EditorTools
{
    /// <summary>
    /// P9-5.5 测试 fixture：
    ///   1. 场景 bundle（scene_p955）：内含空场景 P955ABScene，供 LoadABScene 验证；
    ///   2. 加密 bundle（enc_p955）：TextAsset bundle 经 XBundleCipher 加密；
    ///      enc_p955_tampered 为篡改副本，用于负例。
    ///
    /// 产物同时写 bundles/Editor/1 与 bundles/Android/1，
    /// Editor Play 与 APK 复验共用同一份路径规则。
    /// </summary>
    public static class P955FixtureBuilder
    {
        private const string SceneBundleName = "scene_p955";
        private const string EncryptedBundleName = "enc_p955";
        private const string EncryptedAssetText = "P9-5.5 encrypted bundle payload";

        [MenuItem("Tools/P9-5.5/Build Fixtures")]
        public static void BuildFixtures()
        {
            string builtScene = BuildSceneBundle();
            string builtEncrypted = BuildResourceBundle(EncryptedBundleName, EncryptedAssetText, "enc_p955.txt");

            if (builtScene == null || builtEncrypted == null)
            {
                Debug.LogError("[P955Fixture] 构建失败，请查看上方错误");
                return;
            }

            byte[] plainBytes = File.ReadAllBytes(builtEncrypted);
            byte[] encrypted = XBundleCipher.Encrypt(plainBytes);

            byte[] tampered = (byte[])encrypted.Clone();
            tampered[tampered.Length - 1] ^= 0xFF;

            string[] platforms = { "Editor", "Android" };
            foreach (string platform in platforms)
            {
                string dir = Path.Combine("Assets/StreamingAssets/bundles", platform, "1");
                Directory.CreateDirectory(dir);

                CopyTo(Path.Combine(dir, SceneBundleName), builtScene);
                File.WriteAllBytes(Path.Combine(dir, EncryptedBundleName), encrypted);
                File.WriteAllBytes(Path.Combine(dir, EncryptedBundleName + "_tampered"), tampered);
            }

            AssetDatabase.Refresh();
            Debug.Log($"[P955Fixture] ✅ scene={SceneBundleName} encrypted={EncryptedBundleName} " +
                      $"size={encrypted.Length} md5={Md5(encrypted)} tampered={EncryptedBundleName}_tampered");
        }

        [MenuItem("Tools/P9-5.5/Clean Fixtures")]
        public static void CleanFixtures()
        {
            string dir = "Assets/StreamingAssets/bundles";
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
                if (File.Exists(dir + ".meta")) File.Delete(dir + ".meta");
            }
            AssetDatabase.Refresh();
            Debug.Log("[P955Fixture] ✅ 已清理 bundles fixture");
        }

        // ============================================================
        //  场景 bundle
        // ============================================================

        private static string BuildSceneBundle()
        {
            const string tempDir = "Assets/_TempP955Scene";
            const string scenePath = tempDir + "/P955ABScene.unity";

            if (Directory.Exists(tempDir)) AssetDatabase.DeleteAsset(tempDir);
            Directory.CreateDirectory(tempDir);

            UnityEngine.SceneManagement.Scene previousActive = SceneManager.GetActiveScene();
            UnityEngine.SceneManagement.Scene tempScene =
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(tempScene);
            var root = new GameObject("P955SceneRoot");
            SceneManager.MoveGameObjectToScene(root, tempScene);
            EditorSceneManager.SaveScene(tempScene, scenePath);
            EditorSceneManager.CloseScene(tempScene, true);
            if (previousActive.IsValid()) SceneManager.SetActiveScene(previousActive);

            AssetDatabase.ImportAsset(scenePath, ImportAssetOptions.ForceUpdate);
            AssetImporter importer = AssetImporter.GetAtPath(scenePath);
            if (importer == null)
            {
                Debug.LogError("[P955Fixture] 场景导入失败: " + scenePath);
                return null;
            }
            importer.assetBundleName = SceneBundleName;
            importer.assetBundleVariant = string.Empty;
            importer.SaveAndReimport();

            string built = BuildBundle(SceneBundleName, scenePath);
            Cleanup(tempDir);
            return built;
        }

        // ============================================================
        //  资源 bundle
        // ============================================================

        private static string BuildResourceBundle(string bundleName, string text, string fileName)
        {
            const string tempDir = "Assets/_TempP955Res";
            string assetPath = tempDir + "/" + fileName;

            if (Directory.Exists(tempDir)) AssetDatabase.DeleteAsset(tempDir);
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(assetPath, text);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            AssetImporter importer = AssetImporter.GetAtPath(assetPath);
            if (importer == null)
            {
                Debug.LogError("[P955Fixture] 资源导入失败: " + assetPath);
                return null;
            }
            importer.assetBundleName = bundleName;
            importer.assetBundleVariant = string.Empty;
            importer.SaveAndReimport();

            string built = BuildBundle(bundleName, assetPath);
            Cleanup(tempDir);
            return built;
        }

        private static string BuildBundle(string bundleName, string assetPath)
        {
            string output = Path.Combine(Path.GetTempPath(), "P955Build_" + bundleName);
            if (Directory.Exists(output)) Directory.Delete(output, true);
            Directory.CreateDirectory(output);

            var builds = new[]
            {
                new AssetBundleBuild
                {
                    assetBundleName = bundleName,
                    assetNames = new[] { assetPath },
                }
            };

            try
            {
                var manifest = BuildPipeline.BuildAssetBundles(
                    output, builds, BuildAssetBundleOptions.None, EditorUserBuildSettings.activeBuildTarget);
                if (manifest == null)
                {
                    Debug.LogError("[P955Fixture] BuildAssetBundles 返回 null: " + bundleName);
                    return null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[P955Fixture] 构建异常: " + bundleName + " → " + ex.Message);
                return null;
            }

            string built = Path.Combine(output, bundleName);
            if (!File.Exists(built)) built = Path.Combine(output, bundleName + ".assetbundle");
            if (!File.Exists(built))
            {
                Debug.LogError("[P955Fixture] 找不到构建产物: " + bundleName);
                return null;
            }
            return built;
        }

        private static void Cleanup(string tempDir)
        {
            if (Directory.Exists(tempDir)) AssetDatabase.DeleteAsset(tempDir);
        }

        private static void CopyTo(string dest, string source)
        {
            File.Copy(source, dest, true);
        }

        private static string Md5(byte[] bytes)
        {
            using (var h = MD5.Create())
                return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
