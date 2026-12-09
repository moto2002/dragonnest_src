using System;
using NewFramework.Combat;

namespace GameUI.Battle
{
    /// <summary>
    /// 副本流程驱动器（S7-7）：把原 GameUIFlow 的默认编成构建、房间/波次事件文案、
    /// 刷怪与通关回调收敛为一个宿主无关模块；GameUIFlow 只注入"刷怪/提示/结算/日志"四个回调。
    /// </summary>
    public sealed class XBattleDungeonFlowDriver
    {
        private XDungeonFlow _flow;
        private bool _started;

        /// <summary>当前流程控制器（未启动为 null）。</summary>
        public XDungeonFlow Flow => this._flow;

        /// <summary>流程已启动。</summary>
        public bool Started => this._started;

        /// <summary>当前房间序（0 基，未开始为 -1）。</summary>
        public int RoomIndex => this._flow != null ? this._flow.RoomIndex : -1;

        /// <summary>
        /// 构建默认编成并启动流转。
        /// spawn：波次刷怪（参数为敌人槽位索引）；setLabel：流转文案；cleared：全部清空；log：日志。
        /// </summary>
        public void Start(int enemyCount, Action<int> spawn, Action<string> setLabel, Action cleared, Action<string> log)
        {
            this.Reset();
            if (enemyCount <= 0) return;

            var flow = new XDungeonFlow();
            flow.OnRoomEntered += (roomIndex, room) =>
            {
                string label = room.IsBossRoom ? "首领房" : "第 " + (roomIndex + 1) + " 房间";
                setLabel?.Invoke(label + " · " + room.Name);
                log?.Invoke("[副本流转] 进入 " + label + "：" + room.Name);
            };
            flow.OnWaveEntered += (roomIndex, waveIndex, enemies) =>
            {
                if (spawn != null)
                    for (int i = 0; i < enemies.Count; i++) spawn(enemies[i]);

                bool bossRoom = flow.Config != null && roomIndex >= 0 && roomIndex < flow.Config.Rooms.Count &&
                                flow.Config.Rooms[roomIndex].IsBossRoom;
                string roomLabel = bossRoom ? "首领房" : "第 " + (roomIndex + 1) + " 房间";
                setLabel?.Invoke(roomLabel + " · 第 " + (waveIndex + 1) + " 波 · " + enemies.Count + " 只");
                log?.Invoke("[副本流转] " + roomLabel + " 第 " + (waveIndex + 1) + " 波刷怪 " + enemies.Count + " 只");
            };
            flow.OnRoomCleared += roomIndex =>
            {
                setLabel?.Invoke("房间清空，流转中…");
                log?.Invoke("[副本流转] 房间 " + (roomIndex + 1) + " 清空");
            };
            flow.OnDungeonCleared += () =>
            {
                log?.Invoke("[副本流转] 全部房间清空，副本通关");
                cleared?.Invoke();
            };

            this._flow = flow;
            flow.Start(BuildDefaultConfig(enemyCount));
            this._started = true;
        }

        /// <summary>推进流转计时（宿主战斗 tick 内调用）。</summary>
        public void Tick(float deltaTime)
        {
            if (!this._started || this._flow == null) return;
            this._flow.Tick(deltaTime);
        }

        /// <summary>宿主上报击杀（只有当前波内击杀才推进流程）。</summary>
        public void NotifyEnemyKilled(int enemyIndex)
        {
            if (!this._started || this._flow == null) return;
            this._flow.NotifyEnemyKilled(enemyIndex);
        }

        /// <summary>回到未开始（战斗重置/返回主城）。</summary>
        public void Reset()
        {
            this._flow = null;
            this._started = false;
        }

        /// <summary>
        /// 默认编成。数据说明：原作客户端只导出了龙巢入口列表（dragonnestlist，
        /// DragonNestWave 为龙巢内关卡序号），房间/波次的怪物编成在服务端与地图数据中，
        /// 未随 APK 导出——这里按场景目标槽位构建可配置编成：
        /// 普通房间每波 1 只逐波刷，首领房固定 1 只精英（家族见 XBattleDefLibrary.DungeonBossFamilyIdx）。
        /// </summary>
        public static XDungeonConfig BuildDefaultConfig(int enemyCount)
        {
            var config = new XDungeonConfig();
            int bossCount = 1;
            int normalCount = enemyCount - bossCount;
            if (normalCount < 0) normalCount = 0;

            if (normalCount > 0)
            {
                var room = new XDungeonRoomDef { Name = "前厅" };
                for (int i = 0; i < normalCount; i++)
                    room.Waves.Add(new XDungeonWaveDef(1));
                config.Rooms.Add(room);
            }

            var bossRoom = new XDungeonRoomDef { Name = "首领房", IsBossRoom = true };
            bossRoom.Waves.Add(new XDungeonWaveDef(bossCount));
            config.Rooms.Add(bossRoom);
            return config;
        }
    }
}
