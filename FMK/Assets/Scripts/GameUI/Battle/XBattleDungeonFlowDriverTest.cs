using System.Collections.Generic;
using System.Text;

namespace GameUI.Battle
{
    /// <summary>S7-7 副本流程驱动器测试：默认编成 + 房间/波次/通关事件转发（纯 C#）。</summary>
    public static class XBattleDungeonFlowDriverTest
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

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // 1. 默认编成：3 槽 = 前厅 2 波 + 首领房 1 波
            var config = XBattleDungeonFlowDriver.BuildDefaultConfig(3);
            Check(config.Validate() == null, "默认编成合法");
            Check(config.Rooms.Count == 2, "两间房");
            Check(config.Rooms[0].Name == "前厅" && !config.Rooms[0].IsBossRoom && config.Rooms[0].Waves.Count == 2,
                  "前厅 2 波");
            Check(config.Rooms[1].IsBossRoom && config.Rooms[1].Waves.Count == 1, "首领房 1 波");
            Check(config.TotalEnemyCount == 3, "总敌人数 3");

            // 2. 边界：1 槽 = 仅首领房；0 槽不启动
            var one = XBattleDungeonFlowDriver.BuildDefaultConfig(1);
            Check(one.Rooms.Count == 1 && one.Rooms[0].IsBossRoom && one.TotalEnemyCount == 1, "1 槽仅首领房");
            var zero = XBattleDungeonFlowDriver.BuildDefaultConfig(0);
            Check(zero.Validate() == null && zero.TotalEnemyCount == 1, "0 槽仍生成首领房配置（宿主不启动）");

            // 3. 驱动流转：刷怪/文案/通关回调
            var driver = new XBattleDungeonFlowDriver();
            var spawned = new List<int>();
            var labels = new List<string>();
            bool cleared = false;
            var logs = new List<string>();
            driver.Start(3, idx => spawned.Add(idx), label => labels.Add(label), () => cleared = true, log => logs.Add(log));
            Check(driver.Started && driver.Flow != null, "驱动已启动");
            Check(spawned.Count == 0, "启动瞬间尚未刷怪（前置延迟）");

            driver.Tick(1.3f);   // RoomClearDelay 后进入第 1 间
            Check(driver.RoomIndex == 0, "进入前厅");
            Check(labels.Count >= 1 && labels[labels.Count - 1].Contains("前厅"), "前厅文案");

            driver.Tick(1.3f);   // RoomEnterDelay 后刷第 1 波
            Check(spawned.Count == 1 && spawned[0] == 0, "第 1 波刷槽位 0");
            Check(labels[labels.Count - 1].Contains("第 1 波"), "第 1 波文案");

            driver.NotifyEnemyKilled(0);
            driver.Tick(0.9f);   // WaveClearDelay 后第 2 波
            Check(spawned.Count == 2 && spawned[1] == 1, "第 2 波刷槽位 1");

            driver.NotifyEnemyKilled(1);   // 前厅清空
            Check(labels[labels.Count - 1] == "房间清空，流转中…", "房间清空文案");

            driver.Tick(1.3f);   // 进入首领房
            Check(driver.RoomIndex == 1 && labels[labels.Count - 1].Contains("首领房"), "进入首领房");

            driver.Tick(1.3f);   // 首领波刷出
            Check(spawned.Count == 3 && spawned[2] == 2, "首领刷槽位 2");
            Check(!cleared, "首领未死不通关");

            driver.NotifyEnemyKilled(2);
            Check(cleared, "首领死亡触发通关回调");
            Check(logs.Count >= 4, "流转日志已输出");

            // 4. 非当前波击杀忽略
            var driver2 = new XBattleDungeonFlowDriver();
            int spawn2 = 0;
            bool cleared2 = false;
            driver2.Start(2, idx => spawn2++, null, () => cleared2 = true, null);
            driver2.Tick(1.3f);
            driver2.Tick(1.3f);
            driver2.NotifyEnemyKilled(1);   // 槽位 1 不属于当前波
            Check(spawn2 == 1 && !cleared2, "非当前波击杀被忽略");

            // 5. Reset 后停止推进
            driver2.Reset();
            Check(!driver2.Started && driver2.Flow == null, "Reset 清空流程");
            driver2.Tick(10f);
            Check(spawn2 == 1, "Reset 后不再刷怪");

            // 6. 0 敌人不启动
            var driver3 = new XBattleDungeonFlowDriver();
            driver3.Start(0, null, null, null, null);
            Check(!driver3.Started, "0 敌人不启动");

            string result = "[S7-7] 副本流程驱动器测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
