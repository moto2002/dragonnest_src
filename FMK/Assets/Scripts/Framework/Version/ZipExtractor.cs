using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace NewFramework.Version
{
    /// <summary>
    /// ZIP 整包解压器（P9-1.1）。
    ///
    /// 原版依据：IXNGUI.XNGUIDecompressZipBytes(zipFile, byte[] stream) 表明整包以
    /// 内存 zip bytes 形式进入解压流程；容器解析实现在缺失的 NGUI 层，无法逆向恢复。
    /// 这里实现公开的 ZIP 容器规范 + deflate 数据段（与原版
    /// Unity.IO.Compression.DeflateStream 的压缩算法一致），标准 zip 打包工具产物即可用。
    ///
    /// 安全约束：拒绝绝对路径与 ../ 路径穿越条目；输出目录由调用方保证。
    /// </summary>
    public static class ZipExtractor
    {
        public sealed class Result
        {
            /// <summary>成功解出的文件数（目录条目不计）。</summary>
            public int ExtractedCount;

            /// <summary>解出的条目名（zip 内相对路径，验收断言用）。</summary>
            public List<string> Files = new List<string>();
        }

        /// <summary>
        /// 解压全部条目到 outDir（不存在则创建）。onRatio 每处理完一个条目回调一次（0~1）。
        /// 任何条目失败抛异常，由调用方（AsyncRequestQueue）转成 HasError。
        /// </summary>
        public static Result ExtractAll(byte[] zip, string outDir, Action<float> onRatio)
        {
            if (zip == null || zip.Length == 0)
                throw new InvalidDataException("zip bytes is null or empty");
            if (string.IsNullOrEmpty(outDir))
                throw new ArgumentException("outDir is empty");

            Directory.CreateDirectory(outDir);
            var result = new Result();

            using (var ms = new MemoryStream(zip))
            using (var archive = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                int total = archive.Entries.Count;
                int done = 0;

                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string target = SafePath(outDir, entry.FullName);

                    if (entry.FullName.EndsWith("/"))
                    {
                        // 目录条目
                        Directory.CreateDirectory(target);
                    }
                    else
                    {
                        string dir = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                        using (Stream entryStream = entry.Open())
                        using (var fileStream = new FileStream(target, FileMode.Create, FileAccess.Write))
                        {
                            entryStream.CopyTo(fileStream);
                        }
                        result.Files.Add(entry.FullName);
                        result.ExtractedCount++;
                    }

                    done++;
                    onRatio?.Invoke(total > 0 ? (float)done / total : 1f);
                }
            }

            return result;
        }

        /// <summary>拒绝绝对路径与 ../ 穿越，返回 outDir 下的规整目标路径。</summary>
        private static string SafePath(string outDir, string entryName)
        {
            string normalized = entryName.Replace('\\', '/');
            if (Path.IsPathRooted(normalized) ||
                normalized.StartsWith("../", StringComparison.Ordinal) ||
                normalized.Contains("/../"))
            {
                throw new InvalidDataException("zip entry escapes output dir: " + entryName);
            }
            return Path.Combine(outDir, normalized.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
