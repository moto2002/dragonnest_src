using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NewFramework.Core
{
    /// <summary>
    /// S8 框架基础能力自测：事件总线 / 本地存档 / 帧率策略。
    /// 调用：NewFramework.Core.XFrameworkCoreTest.RunAll()
    /// </summary>
    public static class XFrameworkCoreTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        private struct IntEvent
        {
            public int v;
        }

        private struct StrEvent
        {
            public string v;
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            TestEventBus();
            TestSaveStore();
            TestFramePolicy();

            string result = "[S8] 框架基础能力测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        // ============================================================
        //  事件总线
        // ============================================================

        private static void TestEventBus()
        {
            XEventBus bus = XEventBus.singleton;
            bus.ClearAll();

            int a = 0;
            int b = 0;
            Action<IntEvent> ha = e => a += e.v;
            Action<IntEvent> hb = e => b += e.v;

            IDisposable tokenA = bus.Subscribe(ha);
            IDisposable tokenB = bus.Subscribe(hb);
            Check(bus.GetHandlerCount<IntEvent>() == 2, "事件总线：订阅计数 2");
            Check(tokenA != null && tokenB != null, "事件总线：订阅返回令牌");

            bus.Publish(new IntEvent { v = 3 });
            Check(a == 3 && b == 3, "事件总线：多订阅者同时收到");

            tokenA.Dispose();
            Check(bus.GetHandlerCount<IntEvent>() == 1, "事件总线：令牌释放后计数 1");
            tokenA.Dispose(); // 幂等，不应抛异常
            bus.Publish(new IntEvent { v = 2 });
            Check(a == 3 && b == 5, "事件总线：释放后不再接收");

            bus.Unsubscribe(hb);
            Check(bus.GetHandlerCount<IntEvent>() == 0, "事件总线：显式退订后计数 0");

            // 不同类型通道互不干扰
            int strCount = 0;
            bus.Subscribe<StrEvent>(e => strCount++);
            bus.Publish(new IntEvent { v = 9 });
            Check(strCount == 0, "事件总线：类型隔离");
            bus.Publish(new StrEvent { v = "x" });
            Check(strCount == 1, "事件总线：对应类型正常投递");

            bus.ClearAll();
            Check(bus.GetHandlerCount<IntEvent>() == 0 && bus.GetHandlerCount<StrEvent>() == 0,
                  "事件总线：ClearAll 清空");
        }

        // ============================================================
        //  本地存档
        // ============================================================

        private static void TestSaveStore()
        {
            string path = Path.Combine(Application.persistentDataPath,
                                       "__xsave_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var store = new XSaveStore();
                store.Init(path);

                Check(!store.Has("s"), "存档：初始无键");
                Check(store.GetInt("missing", 7) == 7, "存档：缺失键返回默认值");

                store.SetString("s", "hello");
                store.SetInt("i", 42);
                store.SetFloat("f", 1.5f);
                store.SetBool("b", true);

                Check(store.GetString("s") == "hello", "存档：string 读写");
                Check(store.GetInt("i") == 42, "存档：int 读写");
                Check(Mathf.Abs(store.GetFloat("f") - 1.5f) < 1e-4f, "存档：float 读写");
                Check(store.GetBool("b"), "存档：bool 读写");
                Check(store.Dirty, "存档：写入后置脏");

                Check(store.Save(), "存档：落盘成功");
                Check(File.Exists(path), "存档：文件已生成");
                Check(!store.Dirty, "存档：落盘后清脏");

                // 新实例重新读盘，验证持久化
                var loaded = new XSaveStore();
                loaded.Init(path);
                Check(loaded.GetString("s") == "hello", "存档：重载 string");
                Check(loaded.GetInt("i") == 42, "存档：重载 int");
                Check(loaded.GetBool("b"), "存档：重载 bool");

                Check(loaded.Delete("s"), "存档：删除存在的键");
                Check(!loaded.Has("s"), "存档：删除后不存在");
                loaded.Clear();
                Check(loaded.Count == 0, "存档：清空");
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch { /* 测试清理失败忽略 */ }
            }
        }

        // ============================================================
        //  帧率策略
        // ============================================================

        private static void TestFramePolicy()
        {
            int oldFps = Application.targetFrameRate;
            int oldSleep = Screen.sleepTimeout;
            try
            {
                Check(XFramePolicy.ResolveDefaultFps() > 0, "帧率：平台默认值有效");

                XFramePolicy.Apply(45, 60);
                Check(XFramePolicy.TargetFrameRate == 45, "帧率：记录目标帧率");
                Check(Application.targetFrameRate == 45, "帧率：写入 targetFrameRate");
                Check(XFramePolicy.SleepTimeoutSeconds == 60, "帧率：记录息屏超时");
                // 桌面编辑器会忽略正的息屏秒数（移动端才生效），这里只在移动端强校验系统值
                Check(Screen.sleepTimeout == 60 || !Application.isMobilePlatform,
                      "帧率：写入 sleepTimeout（移动端校验）");

                XFramePolicy.Apply();
                Check(XFramePolicy.TargetFrameRate == XFramePolicy.ResolveDefaultFps(),
                      "帧率：null 使用平台默认");
            }
            finally
            {
                XFramePolicy.Apply(oldFps, oldSleep);
            }
        }
    }
}
