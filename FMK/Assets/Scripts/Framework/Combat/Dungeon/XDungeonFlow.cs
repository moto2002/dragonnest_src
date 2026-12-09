using System;
using System.Collections.Generic;

namespace NewFramework.Combat
{
    /// <summary>副本流转状态（S6 副本流程）。</summary>
    public enum XDungeonFlowState
    {
        /// <summary>未开始。</summary>
        Idle = 0,
        /// <summary>进入房间：延迟后刷第一波。</summary>
        RoomEnter = 1,
        /// <summary>波次进行中：等待玩家清完当前波。</summary>
        WaveActive = 2,
        /// <summary>波次清空：间隔后刷下一波。</summary>
        WaveClear = 3,
        /// <summary>房间清空：间隔后流转下一间（或通关）。</summary>
        RoomClear = 4,
        /// <summary>全部房间清空，副本通关。</summary>
        DungeonClear = 5,
    }

    /// <summary>波次定义：同时生成的一组敌人。</summary>
    public sealed class XDungeonWaveDef
    {
        public int EnemyCount = 1;

        public XDungeonWaveDef() { }

        public XDungeonWaveDef(int enemyCount) { this.EnemyCount = enemyCount; }
    }

    /// <summary>房间定义：按序刷完全部波次后流转下一间。</summary>
    public sealed class XDungeonRoomDef
    {
        public string Name = "房间";

        /// <summary>首领房（最后一间）：对应敌方精英/BOSS。</summary>
        public bool IsBossRoom;

        public readonly List<XDungeonWaveDef> Waves = new List<XDungeonWaveDef>();
    }

    /// <summary>
    /// 副本流程配置：房间 → 波次 → 敌人的三层编成。
    ///
    /// 数据说明：原作客户端只导出了龙巢入口列表（dragonnestlist，DragonNestWave 为
    /// 龙巢内关卡序号），房间/波次的怪物编成在服务端与地图数据中，未随 APK 导出。
    /// 故编成走可配置数据结构，由宿主按场景目标槽位构建，默认编成保持现有战斗节奏。
    /// </summary>
    public sealed class XDungeonConfig
    {
        public readonly List<XDungeonRoomDef> Rooms = new List<XDungeonRoomDef>();

        /// <summary>进入房间后到刷第一波的间隔（秒）。</summary>
        public float RoomEnterDelay = 1.2f;

        /// <summary>当前波清空到刷下一波的间隔（秒）。</summary>
        public float WaveClearDelay = 0.8f;

        /// <summary>房间清空到流转下一间的间隔（秒）。</summary>
        public float RoomClearDelay = 1.2f;

        /// <summary>全部波次敌人总数（应与宿主场景目标槽位数一致）。</summary>
        public int TotalEnemyCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < this.Rooms.Count; i++)
                {
                    var room = this.Rooms[i];
                    if (room == null) continue;
                    for (int w = 0; w < room.Waves.Count; w++)
                        total += room.Waves[w] != null ? MathfMaxOne(room.Waves[w].EnemyCount) : 0;
                }
                return total;
            }
        }

        private static int MathfMaxOne(int v) { return v < 1 ? 1 : v; }

        /// <summary>配置校验：通过返回 null，否则返回错误描述。</summary>
        public string Validate()
        {
            if (this.Rooms == null || this.Rooms.Count == 0) return "房间列表为空";
            for (int i = 0; i < this.Rooms.Count; i++)
            {
                var room = this.Rooms[i];
                if (room == null) return "第 " + i + " 房间为空";
                if (room.Waves == null || room.Waves.Count == 0) return "第 " + i + " 房间无波次";
                for (int w = 0; w < room.Waves.Count; w++)
                {
                    if (room.Waves[w] == null || room.Waves[w].EnemyCount < 1)
                        return "第 " + i + " 房间第 " + w + " 波敌人数非法";
                }
            }
            return null;
        }
    }

    /// <summary>
    /// 副本流转控制器（纯 C#、固定步长可单测）：房间 → 波次 → 清怪 → 流转。
    /// 敌人槽位按"全波次顺序展开"编号：第 k 个敌人索引 = 前面所有波次敌人总数 + k。
    /// 控制器只做状态与计时，不认识 GameObject；生成/表现由宿主（GameUIFlow）接线。
    /// </summary>
    public sealed class XDungeonFlow
    {
        // ============================================================
        //  事件
        // ============================================================

        /// <summary>进入房间（含副本开始的第一间）。</summary>
        public event Action<int, XDungeonRoomDef> OnRoomEntered;

        /// <summary>波次开始（参数：房间序、波次序、本波敌人槽位索引）。</summary>
        public event Action<int, int, IReadOnlyList<int>> OnWaveEntered;

        /// <summary>房间清空（Boss 房清空即触发通关，不另发事件）。</summary>
        public event Action<int> OnRoomCleared;

        /// <summary>全部房间清空，副本通关。</summary>
        public event Action OnDungeonCleared;

        // ============================================================
        //  状态
        // ============================================================

        private XDungeonConfig _config;
        private XDungeonFlowState _state = XDungeonFlowState.Idle;
        private float _timer;
        private int _roomIndex = -1;
        private int _waveIndex = -1;
        private int _waveRemaining;
        private int _waveFirstIndex;
        private readonly List<int> _waveEnemies = new List<int>();

        public XDungeonFlowState State => this._state;

        /// <summary>当前房间序（0 基，未开始为 -1）。</summary>
        public int RoomIndex => this._roomIndex;

        /// <summary>当前波次序（房间内 0 基，未开始为 -1）。</summary>
        public int WaveIndex => this._waveIndex;

        /// <summary>当前波剩余敌人数。</summary>
        public int WaveRemaining => this._waveRemaining;

        public XDungeonConfig Config => this._config;

        /// <summary>该槽位敌人是否已生成（按当前流转进度累计判断，不含死亡状态）。</summary>
        public bool IsEnemySpawned(int enemyIndex)
        {
            if (this._state == XDungeonFlowState.Idle || this._state == XDungeonFlowState.DungeonClear)
                return false;
            return enemyIndex >= 0 && enemyIndex < this._waveFirstIndex + this._waveEnemies.Count;
        }

        // ============================================================
        //  推进
        // ============================================================

        /// <summary>开始副本。配置非法时抛出（宿主构建期即应校验）。</summary>
        public void Start(XDungeonConfig config)
        {
            string error = config != null ? config.Validate() : "配置为空";
            if (error != null) throw new ArgumentException("副本配置非法: " + error, nameof(config));

            this._config = config;
            this._roomIndex = -1;
            this._waveIndex = -1;
            this._waveRemaining = 0;
            this._waveFirstIndex = 0;
            this._waveEnemies.Clear();
            this._state = XDungeonFlowState.RoomClear;   // 借用流转延迟进入第一间
            this._timer = config.RoomClearDelay;
        }

        /// <summary>回到未开始（战斗重置用）。</summary>
        public void Reset()
        {
            this._config = null;
            this._state = XDungeonFlowState.Idle;
            this._roomIndex = -1;
            this._waveIndex = -1;
            this._waveRemaining = 0;
            this._waveFirstIndex = 0;
            this._waveEnemies.Clear();
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f) deltaTime = 0f;

            switch (this._state)
            {
                case XDungeonFlowState.RoomClear:
                    // 等待流转间隔（副本开始的第一间也走这里，RoomClearDelay 前置）
                    this._timer -= deltaTime;
                    if (this._timer > 0f) return;
                    this.EnterRoom(this._roomIndex + 1);
                    break;

                case XDungeonFlowState.RoomEnter:
                    this._timer -= deltaTime;
                    if (this._timer > 0f) return;
                    this.BeginWave(0);
                    break;

                case XDungeonFlowState.WaveClear:
                    this._timer -= deltaTime;
                    if (this._timer > 0f) return;
                    this.BeginWave(this._waveIndex + 1);
                    break;

                case XDungeonFlowState.WaveActive:
                case XDungeonFlowState.Idle:
                case XDungeonFlowState.DungeonClear:
                    break;
            }
        }

        private void EnterRoom(int roomIndex)
        {
            this._roomIndex = roomIndex;
            this._waveIndex = -1;
            var room = this._config.Rooms[roomIndex];
            this._state = XDungeonFlowState.RoomEnter;
            this._timer = this._config.RoomEnterDelay;
            this.OnRoomEntered?.Invoke(roomIndex, room);
        }

        private void BeginWave(int waveIndex)
        {
            var room = this._config.Rooms[this._roomIndex];
            var wave = room.Waves[waveIndex];

            // 槽位索引：前面所有波次的敌人总数为起点，顺序展开
            int first = 0;
            for (int r = 0; r <= this._roomIndex; r++)
            {
                var iter = this._config.Rooms[r];
                int waveEnd = r < this._roomIndex ? iter.Waves.Count : waveIndex;
                for (int w = 0; w < waveEnd; w++)
                    first += iter.Waves[w].EnemyCount;
            }

            this._waveIndex = waveIndex;
            this._waveFirstIndex = first;
            this._waveRemaining = wave.EnemyCount;
            this._waveEnemies.Clear();
            for (int i = 0; i < wave.EnemyCount; i++)
                this._waveEnemies.Add(first + i);

            this._state = XDungeonFlowState.WaveActive;
            this.OnWaveEntered?.Invoke(this._roomIndex, waveIndex, this._waveEnemies);
        }

        /// <summary>宿主上报击杀。非当前波/非进行中的击杀忽略。</summary>
        public void NotifyEnemyKilled(int enemyIndex)
        {
            if (this._state != XDungeonFlowState.WaveActive) return;
            if (!this._waveEnemies.Contains(enemyIndex)) return;

            this._waveRemaining--;
            if (this._waveRemaining > 0) return;

            var room = this._config.Rooms[this._roomIndex];
            if (this._waveIndex + 1 < room.Waves.Count)
            {
                // 还有下一波：短暂停顿后继续刷
                this._state = XDungeonFlowState.WaveClear;
                this._timer = this._config.WaveClearDelay;
                return;
            }

            // 房间清空
            this.OnRoomCleared?.Invoke(this._roomIndex);
            if (this._roomIndex + 1 < this._config.Rooms.Count)
            {
                this._state = XDungeonFlowState.RoomClear;
                this._timer = this._config.RoomClearDelay;
                return;
            }

            // 最后一间清空 → 通关
            this._state = XDungeonFlowState.DungeonClear;
            this.OnDungeonCleared?.Invoke();
        }
    }
}
