using System;
using UnityEngine;

namespace NewFramework.Core
{
    /// <summary>
    /// 跨平台路径规则集中处（原工程散落在 XPlatform / XResourceLoaderMgr / XUpdater 里）。
    ///
    /// 解决三类差异：
    ///   1. StreamingAssets 根路径在各平台协议不同：
    ///        Editor / Windows / iOS → 普通绝对路径（file:// 可直接用）
    ///        Android               → "jar:file:///.../base.apk!/assets"，不能用 Path.Combine
    ///   2. 内置版本文件名带平台后缀（原版 XUpdater.Preparing）：
    ///        iOS → ios-version，Android → android-version，其他 → buildin-version
    ///   3. 本地绝对路径 → URL 时需要 file:///（Windows）或 file://（Unix）
    /// </summary>
    public static class XPath
    {
        public const string BuildinVersionFile = "buildin-version";
        public const string IOSVersionFile = "ios-version";
        public const string AndroidVersionFile = "android-version";

        /// <summary>
        /// 内置版本文件的平台后缀规则。对应原版 Preparing() 里按平台读不同文件名。
        /// </summary>
        public static string GetVersionFileName(RuntimePlatform platform)
        {
            switch (platform)
            {
                case RuntimePlatform.IPhonePlayer: return IOSVersionFile;
                case RuntimePlatform.Android:      return AndroidVersionFile;
                default:                           return BuildinVersionFile;
            }
        }

        /// <summary>
        /// 拼接 StreamingAssets 下的相对路径。Android 的根是 jar: URL，必须手工拼 '/'。
        /// </summary>
        public static string CombineStreamingAssets(string relative)
        {
            string root = Application.streamingAssetsPath.Replace('\\', '/').TrimEnd('/');
            return root + "/" + (relative ?? string.Empty).TrimStart('/');
        }

        /// <summary>是否为 UnityWebRequest 专用协议（jar: / http: / https:），这类地址不能交给 System.IO。</summary>
        public static bool IsWebUrl(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.StartsWith("jar:", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>本地绝对路径转 file:// URL（Windows 需要三斜杠）。</summary>
        public static string ToFileUrl(string localPath)
        {
            if (string.IsNullOrEmpty(localPath)) return string.Empty;
            if (IsWebUrl(localPath) || localPath.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                return localPath;

            string p = localPath.Replace('\\', '/');
            bool windowsDrive = p.Length >= 2 && p[1] == ':';
            return windowsDrive ? "file:///" + p : "file://" + p;
        }

        /// <summary>统一分隔符为 '/'，去掉尾部斜杠。</summary>
        public static string Normalize(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            return path.Replace('\\', '/').TrimEnd('/');
        }

        /// <summary>
        /// 同步读取 StreamingAssets 文本。
        /// Editor / Standalone / iOS → System.IO 直接读；
        /// Android → 文件打进 APK（jar 内），File API 读不到，改走 AssetManager（同步，启动期小文件可接受）。
        /// </summary>
        public static string ReadStreamingAssetsText(string relative)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = up.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var assets = activity.Call<AndroidJavaObject>("getAssets"))
                using (var stream = assets.Call<AndroidJavaObject>("open", relative))
                using (var reader = new AndroidJavaObject(
                    "java.io.BufferedReader",
                    new AndroidJavaObject("java.io.InputStreamReader", stream)))
                {
                    var sb = new System.Text.StringBuilder();
                    string line;
                    while ((line = reader.Call<string>("readLine")) != null)
                    {
                        if (sb.Length > 0) sb.Append('\n');
                        sb.Append(line);
                    }
                    return sb.ToString();
                }
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XPath] AssetManager read failed: ", relative, " ", ex.Message);
                return null;
            }
#else
            string full = CombineStreamingAssets(relative);
            if (IsWebUrl(full)) return null;
            try { return System.IO.File.ReadAllText(full); }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XPath] ReadStreamingAssetsText failed: ", full, " ", ex.Message);
                return null;
            }
#endif
        }

        /// <summary>
        /// 按平台后缀规则读取内置版本文件；平台专用文件缺失时回退 buildin-version。
        /// </summary>
        public static string ReadVersionText(RuntimePlatform platform)
        {
            string text = ReadStreamingAssetsText(GetVersionFileName(platform));
            if (string.IsNullOrEmpty(text) && GetVersionFileName(platform) != BuildinVersionFile)
                text = ReadStreamingAssetsText(BuildinVersionFile);
            return text;
        }
    }
}
