using System;
using System.IO;

namespace NewFramework.Core
{
    /// <summary>
    /// 目录操作门面（对应反编译工程 XUtliPoolLib.XDirectory）。
    /// 与 <see cref="XFile"/> 一样只用于可写目录；StreamingAssets 走资源管线。
    /// </summary>
    public static class XDirectory
    {
        public static DirectoryInfo CreateDirectory(string path) => Directory.CreateDirectory(path);

        public static void Delete(string path) => Directory.Delete(path);

        public static bool Exists(string path) => Directory.Exists(path);

        public static DateTime GetCreationTime(string path) => Directory.GetCreationTime(path);

        public static string GetCurrentDirectory() => Directory.GetCurrentDirectory();

        public static string[] GetDirectories(string path) => Directory.GetDirectories(path);

        public static string[] GetDirectories(string path, string searchPattern) => Directory.GetDirectories(path, searchPattern);

        public static string[] GetDirectories(string path, string searchPattern, SearchOption searchOption)
            => Directory.GetDirectories(path, searchPattern, searchOption);

        public static string GetDirectoryRoot(string path) => Directory.GetDirectoryRoot(path);

        public static string[] GetFiles(string path) => Directory.GetFiles(path);

        public static string[] GetFiles(string path, string searchPattern) => Directory.GetFiles(path, searchPattern);

        public static string[] GetFileSystemEntries(string path) => Directory.GetFileSystemEntries(path);

        public static string[] GetFileSystemEntries(string path, string searchPattern) => Directory.GetFileSystemEntries(path, searchPattern);

        public static DirectoryInfo GetParent(string path) => Directory.GetParent(path);

        public static void Move(string sourceDirName, string destDirName) => Directory.Move(sourceDirName, destDirName);
    }
}
