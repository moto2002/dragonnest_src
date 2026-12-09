using System;
using NewFramework.Combat;

namespace GameUI.Battle
{
    /// <summary>缓放技能的自动接近判定结果（S7-7）。</summary>
    public enum XQueuedApproachStep
    {
        /// <summary>无需接近。</summary>
        None = 0,
        /// <summary>距离过远，向目标移动。</summary>
        Move = 1,
        /// <summary>已进入射程，停下等待补放。</summary>
        Stop = 2,
        /// <summary>条件失效（受击/超时/无目标），已取消。</summary>
        Cancel = 3,
    }

    /// <summary>
    /// 技能 AI 状态中枢（S7-7）：职业技能槽游标与冷却、手动缓放技能状态机
    /// （原 GameUIFlow 的 _classSkillCursor / _classSkillCd / _classSkillCdTotal / _queuedSkill* 字段）。
    /// 只做状态与规则，不含输入采集/施法执行/位移——宿主通过回调查询与执行。
    /// 时间显式传入（now），便于单测。
    /// </summary>
    public sealed class XBattleSkillAi
    {
        /// <summary>旧 3 槽职业路径槽位数。</summary>
        public const int ClassSlotCount = 3;

        /// <summary>6 槽配装路径槽位数。</summary>
        public const int SkillSlotCount = 6;

        /// <summary>缓放技能总有效期（秒）：期间持续尝试补放。</summary>
        public const float QueueHold = 2.5f;

        /// <summary>缓放首次重试延迟（秒）。</summary>
        public const float QueueRetryDelay = 0.1f;

        /// <summary>缓放失败后的重试间隔（秒）。</summary>
        public const float QueueRetryInterval = 0.2f;

        /// <summary>施法中续期（秒）：长技能期间不丢输入。</summary>
        public const float QueueRenewHold = 1.5f;

        /// <summary>越界自动接近的有效期（秒）。</summary>
        public const float ApproachDeadline = 2f;

        /// <summary>进入射程的判定余量（米）。</summary>
        public const float ApproachEpsilon = 0.05f;

        private readonly float[] _cooldown = new float[SkillSlotCount];
        private readonly float[] _cooldownTotal = new float[SkillSlotCount];
        private int _cursor;

        private int _queuedSlot = -1;
        private float _queueDeadline;
        private float _queueRetryAt;
        private bool _needApproach;
        private float _approachRange;
        private float _approachDeadline;

        /// <summary>是否有缓放的技能点击。</summary>
        public bool HasQueued => this._queuedSlot >= 0;

        /// <summary>缓放的槽位（-1 = 无）。</summary>
        public int QueuedSlot => this._queuedSlot;

        /// <summary>是否处于越界自动接近阶段。</summary>
        public bool NeedApproach => this._needApproach;

        /// <summary>槽位冷却剩余（秒）。</summary>
        public float CooldownRemaining(int slot)
        {
            return slot >= 0 && slot < this._cooldown.Length ? this._cooldown[slot] : 0f;
        }

        /// <summary>槽位冷却总时长（秒，HUD 显示用）。</summary>
        public float CooldownTotal(int slot)
        {
            return slot >= 0 && slot < this._cooldownTotal.Length ? this._cooldownTotal[slot] : 0f;
        }

        /// <summary>槽位是否冷却中。</summary>
        public bool IsCoolingDown(int slot)
        {
            return this.CooldownRemaining(slot) > 0f;
        }

        /// <summary>开始槽位冷却。</summary>
        public void StartCooldown(int slot, float total)
        {
            if (slot < 0 || slot >= this._cooldown.Length) return;
            this._cooldownTotal[slot] = total;
            this._cooldown[slot] = total;
        }

        /// <summary>推进全部槽位冷却。</summary>
        public void TickCooldowns(float deltaTime)
        {
            for (int i = 0; i < this._cooldown.Length; i++)
                if (this._cooldown[i] > 0f)
                    this._cooldown[i] = Math.Max(0f, this._cooldown[i] - Math.Max(0f, deltaTime));
        }

        /// <summary>清空全部冷却与游标（开战/换职业重建）。</summary>
        public void ResetCooldowns()
        {
            for (int i = 0; i < this._cooldown.Length; i++)
            {
                this._cooldown[i] = 0f;
                this._cooldownTotal[i] = 0f;
            }
            this._cursor = 0;
        }

        /// <summary>从游标起算的第 n 个槽位（轮换尝试顺序）。</summary>
        public int SlotFromCursor(int n, int slotCount)
        {
            if (slotCount <= 0) return 0;
            return ((this._cursor % slotCount) + n) % slotCount;
        }

        /// <summary>记录一次成功施放的槽位，游标推进到下一槽。</summary>
        public void MarkCast(int slot, int slotCount)
        {
            if (slotCount <= 0) return;
            this._cursor = (slot + 1) % slotCount;
        }

        /// <summary>当前游标（测试/诊断用）。</summary>
        public int Cursor => this._cursor;

        /// <summary>手动点击被"施放中"拒绝：记住槽位，当前技能结束后补放。</summary>
        public void QueueBusy(int slot, float now)
        {
            if (slot < 0) return;
            this._queuedSlot = slot;
            this._needApproach = false;
            this._queueDeadline = now + QueueHold;
            this._queueRetryAt = now + QueueRetryDelay;
        }

        /// <summary>手动点击越界：记住槽位并先行自动接近，进入射程后补放。</summary>
        public void QueueOutOfRange(int slot, float range, float now)
        {
            if (slot < 0) return;
            this._queuedSlot = slot;
            this._needApproach = true;
            this._approachRange = range > 0f ? range : 0f;
            this._queueDeadline = now + QueueHold;
            this._queueRetryAt = now + QueueRetryDelay;
            this._approachDeadline = now + ApproachDeadline;
        }

        /// <summary>取消缓放与接近。</summary>
        public void CancelQueued()
        {
            this._queuedSlot = -1;
            this._needApproach = false;
        }

        /// <summary>
        /// 推进越界接近判定：传入当前水平距离，返回宿主该执行的动作。
        /// blocked = 受击链中/玩家已死；hasTarget = 当前有目标。
        /// </summary>
        public XQueuedApproachStep TickApproach(float now, bool blocked, bool hasTarget, float distance)
        {
            if (!this._needApproach) return XQueuedApproachStep.None;
            if (blocked || !hasTarget || this._queuedSlot < 0 || now > this._approachDeadline)
            {
                this.CancelQueued();
                return XQueuedApproachStep.Cancel;
            }
            if (distance > this._approachRange - ApproachEpsilon && distance > 0.001f)
                return XQueuedApproachStep.Move;

            // 已进入射程：停止跑动，保留槽位交给补放
            this._needApproach = false;
            return XQueuedApproachStep.Stop;
        }

        /// <summary>
        /// 推进缓放补放（P1-3：施法裁决走 ISkillFlow）：casting 由 flow.IsCasting 推导；
        /// flow 为空视为未施法。active 与 tryCast 由宿主提供。
        /// </summary>
        public bool TickQueued(float now, ISkillFlow flow, bool active, Func<int, bool> tryCast)
        {
            return this.TickQueued(now, flow != null && flow.IsCasting, active, tryCast);
        }

        /// <summary>
        /// 推进缓放补放：casting = 当前技能施放中（续期）；active = 战斗与玩家状态允许；
        /// tryCast(slot) 由宿主执行真实施法并返回是否成功。
        /// 返回 true = 本帧补放成功。
        /// </summary>
        public bool TickQueued(float now, bool casting, bool active, Func<int, bool> tryCast)
        {
            if (this._queuedSlot < 0) return false;
            if (!active)
            {
                this.CancelQueued();
                return false;
            }
            if (casting)
            {
                // 技能施放期间持续续期：缓存的点击在技能结束后补放，不丢输入
                this._queueDeadline = now + QueueRenewHold;
                return false;
            }
            if (now > this._queueDeadline)
            {
                this.CancelQueued();
                return false;
            }
            // 越界接近中：等宿主把距离拉进射程再放
            if (this._needApproach) return false;
            if (now < this._queueRetryAt) return false;

            int slot = this._queuedSlot;
            // 不先清槽：成功时由宿主施法入口清；失败（CD/距离）保留到 deadline 重试
            bool casted = tryCast != null && tryCast(slot);
            if (!casted) this._queueRetryAt = now + QueueRetryInterval;
            return casted;
        }
    }
}
