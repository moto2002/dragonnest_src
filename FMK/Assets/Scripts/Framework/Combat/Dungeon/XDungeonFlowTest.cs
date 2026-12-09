using System.Collections.Generic;
using NewFramework.Core;

namespace NewFramework.Combat
{
    /// <summary>
    /// S6 副本流转自测（纯 C#、固定步长）。
    /// 调用：execute_code → NewFramework.Combat.XDungeonFlowTest.RunAll()
    /// </summary>
    public static class XDungeonFlowTest
    {
        private static int _pass;
        private static int _total;
        private static readonly List<string> _failures = new List<string>();

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            _failures.Clear();

            TestConfigValidate();
            TestStartEntersFirstRoom();
            TestFirstWaveAfterRoomDelay();
            TestWaveClearNextWave();
            TestRoomClearNextRoom();
            TestDungeonClear();
            TestStrayKillIgnored();
            TestSpawnedQuery();
            TestReset();

            bool ok = _pass == _total;
            string summary = "[S6] 副本流转测试 " + (ok ? "PASS " : "FAIL ") + _pass + "/" + _total;
            XDebug.singleton.AddLog(summary);
            for (int i = 0; i < _failures.Count; i++)
                XDebug.singleton.AddErrorLog("[S6] 失败: " + _failures[i]);
            return summary;
        }

        // ============================================================
        //  构造
        // ============================================================

        /// <summary>默认测试编成：房 1 两波（1+1），房 2 Boss 一波（1），共 3 敌。</summary>
        private static XDungeonConfig NewConfig()
        {
            var room1 = new XDungeonRoomDef { Name = "前厅" };
            room1.Waves.Add(new XDungeonWaveDef(1));
            room1.Waves.Add(new XDungeonWaveDef(1));
            var room2 = new XDungeonRoomDef { Name = "首领房", IsBossRoom = true };
            room2.Waves.Add(new XDungeonWaveDef(1));

            var config = new XDungeonConfig
            {
                RoomEnterDelay = 1f,
                WaveClearDelay = 0.5f,
                RoomClearDelay = 1.5f,
            };
            config.Rooms.Add(room1);
            config.Rooms.Add(room2);
            return config;
        }

        private static XDungeonFlow NewStartedFlow()
        {
            var flow = new XDungeonFlow();
            flow.Start(NewConfig());
            return flow;
        }

        /// <summary>推进到第一波开始（跳过 RoomClearDelay+RoomEnterDelay）。</summary>
        private static void PumpToFirstWave(XDungeonFlow flow)
        {
            flow.Tick(1.5f);   // RoomClear 间隔结束 → 进入房 0
            flow.Tick(1.0f);   // RoomEnter 间隔结束 → 波 0
        }

        // ============================================================
        //  用例
        // ============================================================

        private static void TestConfigValidate()
        {
            var empty = new XDungeonConfig();
            Check(empty.Validate() != null, "空房间列表校验失败");

            var bad = NewConfig();
            bad.Rooms[0].Waves[0].EnemyCount = 0;
            Check(bad.Validate() != null, "波次敌人数 0 校验失败");

            var ok = NewConfig();
            Check(ok.Validate() == null, "合法配置通过校验");
            Check(ok.TotalEnemyCount == 3, "总敌人数 1+1+1=3");
        }

        private static void TestStartEntersFirstRoom()
        {
            var flow = NewStartedFlow();
            Check(flow.State == XDungeonFlowState.RoomClear, "Start 后处于流转等待");
            Check(flow.RoomIndex == -1, "尚未进入任何房间");

            int entered = 0;
            flow.OnRoomEntered += (idx, room) => { entered++; Check(idx == 0 && room.Name == "前厅", "首间为前厅"); };
            flow.Tick(1.5f);
            Check(entered == 1, "流转间隔到 → 进入房 0");
            Check(flow.State == XDungeonFlowState.RoomEnter, "进入房间后等待刷波");
        }

        private static void TestFirstWaveAfterRoomDelay()
        {
            var flow = NewStartedFlow();
            int waves = 0;
            List<int> indices = null;
            flow.OnWaveEntered += (room, wave, enemies) =>
            {
                waves++;
                indices = new List<int>(enemies);
            };
            PumpToFirstWave(flow);
            Check(waves == 1, "房间延迟到 → 刷第一波");
            Check(flow.State == XDungeonFlowState.WaveActive, "波次进行中");
            Check(indices != null && indices.Count == 1 && indices[0] == 0, "第一波敌人槽位 = [0]");
            Check(flow.WaveRemaining == 1, "剩余 1 只");
        }

        private static void TestWaveClearNextWave()
        {
            var flow = NewStartedFlow();
            PumpToFirstWave(flow);
            flow.NotifyEnemyKilled(0);
            Check(flow.State == XDungeonFlowState.WaveClear, "波清空 → 波间停顿");
            Check(flow.WaveRemaining == 0, "波剩余归零");

            List<int> second = null;
            flow.OnWaveEntered += (room, wave, enemies) => second = new List<int>(enemies);
            flow.Tick(0.5f);
            Check(second != null && second.Count == 1 && second[0] == 1, "同房第二波槽位 = [1]");
            Check(flow.WaveIndex == 1, "波次序推进到 1");
            Check(flow.RoomIndex == 0, "仍在房 0");
        }

        private static void TestRoomClearNextRoom()
        {
            var flow = NewStartedFlow();
            // 事件在 NotifyEnemyKilled / Tick 内同步触发，订阅必须在击杀上报前完成
            int cleared = -1;
            int enteredRoom = -1;
            bool bossFlag = false;
            flow.OnRoomCleared += idx => cleared = idx;
            flow.OnRoomEntered += (idx, room) => { enteredRoom = idx; bossFlag = room.IsBossRoom; };

            PumpToFirstWave(flow);
            flow.NotifyEnemyKilled(0);
            flow.Tick(0.5f);              // 第二波开始
            flow.NotifyEnemyKilled(1);

            Check(cleared == 0, "房 0 清空事件");
            Check(flow.State == XDungeonFlowState.RoomClear, "房 0 清空 → 流转停顿");

            flow.Tick(1.5f);
            Check(enteredRoom == 1, "流转进入房 1");
            Check(bossFlag, "房 1 为首领房");
            Check(flow.RoomIndex == 1, "已切到房 1 序号");

            flow.Tick(1.0f);
            Check(flow.WaveIndex == 0 && flow.RoomIndex == 1, "首领房第一波开始");
        }

        private static void TestDungeonClear()
        {
            var flow = NewStartedFlow();
            bool cleared = false;
            flow.OnDungeonCleared += () => cleared = true;

            PumpToFirstWave(flow);
            flow.NotifyEnemyKilled(0);
            flow.Tick(0.5f);
            flow.NotifyEnemyKilled(1);
            flow.Tick(1.5f);
            flow.Tick(1.0f);
            Check(flow.State == XDungeonFlowState.WaveActive, "首领房波次进行中");
            flow.NotifyEnemyKilled(2);

            Check(cleared, "最后一房清空 → 通关事件");
            Check(flow.State == XDungeonFlowState.DungeonClear, "通关终态");
        }

        private static void TestStrayKillIgnored()
        {
            var flow = NewStartedFlow();
            PumpToFirstWave(flow);

            flow.NotifyEnemyKilled(5);    // 不存在的槽位
            flow.NotifyEnemyKilled(2);    // 未生成的槽位（后续波次）
            Check(flow.WaveRemaining == 1, "越界/未生成击杀被忽略");
            Check(flow.State == XDungeonFlowState.WaveActive, "状态不受杂散击杀影响");
        }

        private static void TestSpawnedQuery()
        {
            var flow = NewStartedFlow();
            Check(!flow.IsEnemySpawned(0), "未开始全部未生成");

            PumpToFirstWave(flow);
            Check(flow.IsEnemySpawned(0), "第一波槽位已生成");
            Check(!flow.IsEnemySpawned(1) && !flow.IsEnemySpawned(2), "后续波次未生成");

            flow.NotifyEnemyKilled(0);
            Check(flow.IsEnemySpawned(0), "已生成含已死亡（生成与否与存活无关）");

            flow.Tick(0.5f);
            Check(flow.IsEnemySpawned(0) && flow.IsEnemySpawned(1), "第二波开始后 0/1 都已生成过");
            Check(!flow.IsEnemySpawned(2), "Boss 房敌人未生成");
        }

        private static void TestReset()
        {
            var flow = NewStartedFlow();
            PumpToFirstWave(flow);
            flow.Reset();
            Check(flow.State == XDungeonFlowState.Idle, "Reset → Idle");
            Check(flow.RoomIndex == -1 && flow.WaveIndex == -1, "Reset 清空进度");
            Check(!flow.IsEnemySpawned(0), "Reset 后无已生成槽位");
        }

        // ============================================================
        //  断言
        // ============================================================

        private static void Check(bool condition, string message)
        {
            _total++;
            if (condition) _pass++;
            else _failures.Add(message);
        }
    }
}
