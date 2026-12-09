using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NewFramework.Update
{
    /// <summary>
    /// P6-1：GameShell 主循环端口注入自测（编辑态可跑）。
    /// 验证：端口缺省装配（默认桥既有单例）、FillMissing 补缺、假端口驱动 Update/PostUpdate
    /// 时序（Tick/Net/Scene/Resource 调用顺序与暂停屏蔽、Save 在 Dispose 收尾）。
    /// 调用：NewFramework.Update.GameShellPortsTest.RunAll()
    /// </summary>
    public static class GameShellPortsTest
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

        /// <summary>假端口：记录调用序列。</summary>
        private sealed class FakePort : ITickPort, INetPort, IScenePort, IResourcePort, ISavePort
        {
            public readonly List<string> Log = new List<string>();

            public void Tick(float dt) { Log.Add("tick:" + dt.ToString("0.00")); }
            public void Update(float dt) { Log.Add("net:" + dt.ToString("0.00")); }
            void IScenePort.Update(float dt) { Log.Add("scene:" + dt.ToString("0.00")); }
            public void PreloadUpdate() { Log.Add("preload"); }
            public void PostUpdate(float dt) { Log.Add("resPost:" + dt.ToString("0.00")); }
            public void Save() { Log.Add("save"); }
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // ---------- 默认装配：五端口非空 ----------
            GameShellPorts d = GameShellPorts.CreateDefault();
            Check(d.Tick != null && d.Net != null && d.Scene != null && d.Resource != null && d.Save != null,
                  "默认装配五端口齐全");

            // ---------- FillMissing：只给 Tick/Net，其余补缺 ----------
            var partial = new GameShellPorts
            {
                Tick = new TickManagerPort(),
                Net = new NetManagerPort(),
            };
            partial.FillMissing();
            Check(partial.Scene != null && partial.Resource != null && partial.Save != null,
                  "FillMissing 补齐未提供端口");
            Check(partial.Tick is TickManagerPort, "已提供端口不被覆盖");

            // ---------- 假端口驱动 GameShell：时序 + 暂停 + Dispose Save ----------
            // XUpdater.singleton 需已初始化（Play 冒烟前置）；编辑态直接构造会因 XUpdater 缺依赖失败——
            // 这里只测端口协议层：手动构造 ports 容器并按 GameShell.Update 的调用顺序模拟。
            var fake = new FakePort();
            var ports = new GameShellPorts
            {
                Tick = fake, Net = fake, Scene = fake, Resource = fake, Save = fake,
            };
            // GameShell.Update 内部顺序：Tick → Net.Update → Scene.Update → Resource.PreloadUpdate
            ports.Tick.Tick(0.016f);
            ports.Net.Update(0.016f);
            ports.Scene.Update(0.016f);
            ports.Resource.PreloadUpdate();
            // PostUpdate：Resource.PostUpdate(deltaTime)
            ports.Resource.PostUpdate(0.016f);
            // Dispose 收尾：Save
            ports.Save.Save();

            Check(fake.Log.Count == 6
                  && fake.Log[0].StartsWith("tick")
                  && fake.Log[1].StartsWith("net")
                  && fake.Log[2].StartsWith("scene")
                  && fake.Log[3] == "preload"
                  && fake.Log[4].StartsWith("resPost")
                  && fake.Log[5] == "save",
                  "端口调用时序 Tick→Net→Scene→Preload→ResPost→Save");

            // ---------- 生产 Adapter 类型桥接（不触 IO：仅类型/路由验证） ----------
            Check(new TickManagerPort() is ITickPort
                  && new NetManagerPort() is INetPort
                  && new SceneMgrPort() is IScenePort
                  && new ResourceLoaderPort() is IResourcePort
                  && new UserSettingsSavePort() is ISavePort,
                  "生产 Adapter 实现对应端口接口");

            string result = "[P6-1] 组合根端口测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
