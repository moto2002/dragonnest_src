using System;
using System.IO;
using System.Text;

namespace NewFramework.Core
{
    /// <summary>
    /// 文件读写门面（对应反编译工程 XUtliPoolLib.XFile）。
    ///
    /// 定位：只包装可写目录（persistentDataPath / 日志目录 / 临时目录）的同步 IO。
    /// StreamingAssets 在 Android 上位于 apk 内（jar: 协议），不能直接用 System.IO 读，
    /// 这类读取统一走 <see cref="XPath.CombineStreamingAssets"/> + UnityWebRequest（AssetBundle 管线）。
    /// </summary>
    public static class XFile
    {
        public static void AppendAllText(string path, string contents) => File.AppendAllText(path, contents);

        public static void AppendAllText(string path, string contents, Encoding encoding) => File.AppendAllText(path, contents, encoding);

        public static StreamWriter AppendText(string path) => File.AppendText(path);

        public static void Copy(string sourceFileName, string destFileName) => File.Copy(sourceFileName, destFileName);

        public static void Copy(string sourceFileName, string destFileName, bool overwrite) => File.Copy(sourceFileName, destFileName, overwrite);

        public static FileStream Create(string path) => File.Create(path);

        public static FileStream Create(string path, int bufferSize) => File.Create(path, bufferSize);

        public static StreamWriter CreateText(string path) => File.CreateText(path);

        public static void Delete(string path) => File.Delete(path);

        public static bool Exists(string path) => File.Exists(path);

        public static FileAttributes GetAttributes(string path) => File.GetAttributes(path);

        public static DateTime GetCreationTime(string path) => File.GetCreationTime(path);

        public static DateTime GetCreationTimeUtc(string path) => File.GetCreationTimeUtc(path);

        public static DateTime GetLastAccessTime(string path) => File.GetLastAccessTime(path);

        public static DateTime GetLastWriteTime(string path) => File.GetLastWriteTime(path);

        public static DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(path);

        public static void Move(string sourceFileName, string destFileName) => File.Move(sourceFileName, destFileName);

        public static FileStream Open(string path, FileMode mode) => File.Open(path, mode);

        public static FileStream OpenRead(string path) => File.OpenRead(path);

        public static StreamReader OpenText(string path) => File.OpenText(path);

        public static FileStream OpenWrite(string path) => File.OpenWrite(path);

        public static byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

        public static string[] ReadAllLines(string path) => File.ReadAllLines(path);

        public static string[] ReadAllLines(string path, Encoding encoding) => File.ReadAllLines(path, encoding);

        public static string ReadAllText(string path) => File.ReadAllText(path);

        public static string ReadAllText(string path, Encoding encoding) => File.ReadAllText(path, encoding);

        public static void Replace(string sourceFileName, string destinationFileName, string destinationBackupFileName)
            => File.Replace(sourceFileName, destinationFileName, destinationBackupFileName);

        public static void WriteAllBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

        public static void WriteAllLines(string path, string[] contents) => File.WriteAllLines(path, contents);

        public static void WriteAllLines(string path, string[] contents, Encoding encoding) => File.WriteAllLines(path, contents, encoding);

        public static void WriteAllText(string path, string contents) => File.WriteAllText(path, contents);

        public static void WriteAllText(string path, string contents, Encoding encoding) => File.WriteAllText(path, contents, encoding);
    }
}
