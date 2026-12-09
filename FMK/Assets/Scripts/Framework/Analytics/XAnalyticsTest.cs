using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Analytics
{
    /// <summary>
    /// P9-5.3 埋点 / HttpDNS 自测。
    ///
    /// 调用方式：Editor Play 中用 execute_code 调
    ///   NewFramework.Analytics.XAnalyticsTest.RunAll()
    /// 覆盖：结构化字段（event/uid/ts/extra）、JSON 转义、Console 出口、
    ///       文件出口落盘、远端未注入/抛异常降级、远端成功、DNS 缓存与失败降级。
    /// </summary>
    public static class XAnalyticsTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            var svc = XAnalyticsService.Instance;

            XAnalyticsSink oldSink = svc.Sink;
            string oldUid = svc.Uid;
            string oldDir = svc.FileDirectory;
            Func<string, bool> oldSender = svc.RemoteSender;
            Action<string> oldObserver = svc.RecordObserver;
            Func<DateTime> oldNow = XAnalyticsService.NowProvider;

            Func<string, string> oldResolver = XHttpDns.Resolver;
            int oldTtl = XHttpDns.CacheTtlSeconds;
            Func<DateTime> oldDnsNow = XHttpDns.NowProvider;

            string dir = Path.Combine(Application.temporaryCachePath, "p953_analytics_test");

            try
            {
                XAnalyticsService.NowProvider = () => new DateTime(2026, 11, 24, 12, 0, 0, 123);
                XHttpDns.NowProvider = XAnalyticsService.NowProvider;

                TestRecordShape(svc);
                TestConsoleSink(svc);
                TestFileSink(svc, dir);
                TestRemoteDegrade(svc);
                TestDns();
            }
            finally
            {
                svc.Sink = oldSink;
                svc.Uid = oldUid;
                svc.FileDirectory = oldDir;
                svc.RemoteSender = oldSender;
                svc.RecordObserver = oldObserver;
                XAnalyticsService.NowProvider = oldNow;
                XHttpDns.Resolver = oldResolver;
                XHttpDns.CacheTtlSeconds = oldTtl;
                XHttpDns.NowProvider = oldDnsNow;
                XHttpDns.ClearCache();
                TryDeleteDir(dir);
            }

            bool ok = _pass == _total;
            string summary = "[P9-5.3] 埋点/DNS 测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[P9-5.3] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  记录结构
        // ============================================================

        private static void TestRecordShape(XAnalyticsService svc)
        {
            svc.Sink = XAnalyticsSink.Console;
            svc.Uid = "1001";

            string captured = null;
            svc.RecordObserver = r => captured = r;

            svc.Log(XAnalyticsEvent.Login, "name", "a\"b", "level", "10");

            Check(!string.IsNullOrEmpty(captured), "产生了一条记录");
            Check(captured != null && captured.Contains("\"event\":\"login\""), "字段 event 正确");
            Check(captured != null && captured.Contains("\"uid\":\"1001\""), "字段 uid 正确");
            Check(captured != null && captured.Contains("\"ts\":\"2026-11-24 12:00:00.123\""), "字段 ts 正确");
            Check(captured != null && captured.Contains("\"extra\":{"), "字段 extra 正确");
            Check(captured != null && captured.Contains("\"name\":\"a\\\"b\""), "引号被 JSON 转义");
            Check(captured == svc.LastRecord, "LastRecord 与观察者一致");

            svc.Log(XAnalyticsEvent.Login, "onlyKey");
            Check(svc.LastRecord.Contains("\"onlyKey\":\"\""), "奇数参数按空值补齐");

            svc.RecordObserver = null;
        }

        // ============================================================
        //  出口
        // ============================================================

        private static void TestConsoleSink(XAnalyticsService svc)
        {
            svc.Sink = XAnalyticsSink.Console;
            int before = svc.EmittedCount;
            bool threw = false;

            try
            {
                svc.Log(XAnalyticsEvent.EnterDungeon, "scene", "Dungeon");
            }
            catch (Exception)
            {
                threw = true;
            }

            Check(!threw, "Console 出口不抛异常");
            Check(svc.EmittedCount == before + 1, "Console 出口计数递增");
        }

        private static void TestFileSink(XAnalyticsService svc, string dir)
        {
            TryDeleteDir(dir);

            svc.Sink = XAnalyticsSink.File;
            svc.FileDirectory = dir;
            svc.Log(XAnalyticsEvent.EnterDungeon, "scene", "Dungeon");

            string file = Path.Combine(dir, "analytics_20261124.jsonl");
            Check(File.Exists(file), "文件出口按天创建 jsonl");

            if (!File.Exists(file)) return;

            string text = File.ReadAllText(file);
            Check(text.Contains("\"event\":\"enter_dungeon\""), "文件记录含事件名");
            Check(text.Contains("\"uid\":\"1001\""), "文件记录含 uid");

            svc.Log(XAnalyticsEvent.Settle, "kills", "3", "reward", "200");
            int lines = File.ReadAllLines(file).Length;
            Check(lines == 2, "文件出口逐行追加");

            string[] all = File.ReadAllLines(file);
            Check(lines == 2 && all[1].Contains("\"event\":\"settle\""), "第二行记录为结算事件");
        }

        private static void TestRemoteDegrade(XAnalyticsService svc)
        {
            svc.Sink = XAnalyticsSink.Remote;

            svc.RemoteSender = null;
            bool threw = false;
            try
            {
                svc.Log(XAnalyticsEvent.Login, "mode", "no-sender");
            }
            catch (Exception)
            {
                threw = true;
            }
            Check(!threw, "远端未注入时降级不抛异常");
            Check(svc.LastRecord.Contains("\"mode\":\"no-sender\""), "降级后记录仍完整");

            svc.RemoteSender = r => throw new InvalidOperationException("remote boom");
            threw = false;
            try
            {
                svc.Log(XAnalyticsEvent.Exit, "reason", "exception");
            }
            catch (Exception)
            {
                threw = true;
            }
            Check(!threw, "远端抛异常时降级不抛异常");

            string sent = null;
            svc.RemoteSender = r =>
            {
                sent = r;
                return true;
            };
            svc.Log(XAnalyticsEvent.Exit, "reason", "ok");
            Check(sent != null && sent.Contains("\"event\":\"exit\""), "远端成功收到记录");

            bool rejected = true;
            svc.RemoteSender = r => false;
            try
            {
                svc.Log(XAnalyticsEvent.Exit, "reason", "rejected");
                rejected = false;
            }
            catch (Exception)
            {
                rejected = true;
            }
            Check(!rejected, "远端返回 false 时降级不抛异常");
        }

        // ============================================================
        //  HttpDNS
        // ============================================================

        private static void TestDns()
        {
            XHttpDns.ClearCache();
            XHttpDns.CacheTtlSeconds = 300;

            int calls = 0;
            XHttpDns.Resolver = h =>
            {
                calls++;
                return "10.0.0.1";
            };

            Check(XHttpDns.Resolve("game.example.com") == "10.0.0.1", "注入解析器返回 IP");
            Check(XHttpDns.Resolve("game.example.com") == "10.0.0.1", "解析结果可重复读取");
            Check(calls == 1, "TTL 内命中缓存只解析一次");

            XHttpDns.ClearCache();
            XHttpDns.Resolver = h => throw new InvalidOperationException("dns boom");

            bool threw = false;
            string ip = null;
            try
            {
                ip = XHttpDns.Resolve("p953.invalid");
            }
            catch (Exception)
            {
                threw = true;
            }

            Check(!threw, "DNS 失败不抛异常");
            Check(ip == "p953.invalid", "DNS 失败降级返回原域名");
        }

        // ============================================================
        //  工具
        // ============================================================

        private static void TryDeleteDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (Exception)
            {
                // 清理失败不影响断言
            }
        }

        private static void Check(bool condition, string label)
        {
            _total++;
            if (condition)
            {
                _pass++;
                XDebug.singleton.AddLog("[P9-5.3] PASS " + label);
            }
            else
            {
                _failures.Add(label);
                XDebug.singleton.AddErrorLog("[P9-5.3] FAIL " + label);
            }
        }
    }
}
