using System;
using System.Collections.Generic;
using System.Net;
using NewFramework.Core;

namespace NewFramework.Analytics
{
    /// <summary>
    /// 极简 HttpDNS（P9-5.3）：带 TTL 缓存的可注入解析器。
    ///
    /// 未接入真实 HttpDNS 服务，`Resolver` 是注入点；解析失败依次降级：
    ///   注入解析器 → 系统 DNS → 返回原域名。
    /// 任何失败只打 warning，不抛异常、不阻塞启动。
    /// </summary>
    public static class XHttpDns
    {
        private sealed class Entry
        {
            public string Ip;
            public DateTime ExpireAt;
        }

        private static readonly Dictionary<string, Entry> Cache =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        /// <summary>真实 HttpDNS 注入点：host → ip，返回空表示失败。</summary>
        public static Func<string, string> Resolver { get; set; }

        /// <summary>缓存有效期（秒）。</summary>
        public static int CacheTtlSeconds { get; set; } = 300;

        /// <summary>时间 provider（测试可注入）。</summary>
        public static Func<DateTime> NowProvider { get; set; } = () => DateTime.Now;

        private static bool _warnedFallback;

        /// <summary>解析域名，永远返回可用字符串（失败时返回原域名）。</summary>
        public static string Resolve(string host)
        {
            if (string.IsNullOrEmpty(host)) return host;

            if (Cache.TryGetValue(host, out Entry entry) && entry.ExpireAt > NowProvider())
                return entry.Ip;

            string ip = ResolveByInjected(host);
            if (string.IsNullOrEmpty(ip)) ip = ResolveBySystemDns(host);

            if (string.IsNullOrEmpty(ip))
            {
                if (!_warnedFallback)
                {
                    _warnedFallback = true;
                    XDebug.singleton.AddWarningLog("[XHttpDns] 解析失败，降级使用原域名: ", host);
                }
                return host;
            }

            Cache[host] = new Entry
            {
                Ip = ip,
                ExpireAt = NowProvider().AddSeconds(Math.Max(0, CacheTtlSeconds)),
            };
            return ip;
        }

        public static void ClearCache()
        {
            Cache.Clear();
        }

        private static string ResolveByInjected(string host)
        {
            var resolver = Resolver;
            if (resolver == null) return null;

            try
            {
                return resolver(host);
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XHttpDns] 注入解析器异常: ", ex.Message);
                return null;
            }
        }

        private static string ResolveBySystemDns(string host)
        {
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(host);
                return addresses != null && addresses.Length > 0 ? addresses[0].ToString() : null;
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XHttpDns] 系统 DNS 失败: ", ex.Message);
                return null;
            }
        }
    }
}
