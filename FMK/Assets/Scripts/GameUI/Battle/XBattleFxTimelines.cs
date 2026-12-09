using System;
using System.Collections.Generic;

namespace GameUI.Battle
{
    /// <summary>延迟表现池条目类型（S7-3）：原 GameUIFlow 七个散落 List 池的统一编号。</summary>
    public enum XBattleFxKind
    {
        /// <summary>精英 BOSS 技能预警延迟结算（P9-4.76）。</summary>
        EliteWarning = 0,
        /// <summary>职业技能命中帧延迟结算（P9-4.52）。</summary>
        SkillHit = 1,
        /// <summary>职业技能阶段 FX 延迟播放（P9-4.56）。</summary>
        SkillFx = 2,
        /// <summary>远程箭矢飞行（P9-4.31，持续推进）。</summary>
        EnemyArrow = 3,
        /// <summary>orc 冲撞位移（P9-4.32，持续推进）。</summary>
        EnemyDash = 4,
        /// <summary>蓄力曲线位移（S3，持续推进）。</summary>
        EnemyChargeMove = 5,
        /// <summary>位移操控（S3，持续推进）。</summary>
        EnemyManipulation = 6,
        /// <summary>玩家技能投射物视图（持续推进）。</summary>
        PlayerProjectile = 7,
    }

    /// <summary>时间轴条目：延迟型带 Payload（宿主条目类型），持续型带 TickFn。</summary>
    public sealed class XBattleFxItem
    {
        public XBattleFxKind Kind;
        public int Slot;
        /// <summary>延迟型触发时刻（容器内部时间域）；持续型忽略。</summary>
        public float FireAt;
        /// <summary>延迟型原条目（宿主条目类型，由宿主 HandleFxItem 解释）。</summary>
        public object Payload;
        /// <summary>持续型每帧推进；返回 false = 完成，容器移除条目。</summary>
        public Func<float, bool> TickFn;
    }

    /// <summary>
    /// 战斗表现统一时间轴（S7-3）：延迟触发（Schedule）与持续推进（Track）两类条目，
    /// 死亡/打断/战斗重置的清理收敛为 Cancel/CancelKind/Clear 三处。
    /// 容器只管时间与生命周期；条目处理（dispatch 回调）由宿主实现。
    /// </summary>
    public sealed class XBattleFxTimelines
    {
        private readonly List<XBattleFxItem> _items = new List<XBattleFxItem>();
        private float _time;
        private readonly List<XBattleFxItem> _expired = new List<XBattleFxItem>();

        /// <summary>当前条目数（测试/诊断用）。</summary>
        public int Count => this._items.Count;

        /// <summary>登记延迟触发条目（delay 秒后经 dispatch 回调宿主处理）。</summary>
        public void Schedule(XBattleFxKind kind, int slot, float delay, object payload)
        {
            this._items.Add(new XBattleFxItem
            {
                Kind = kind,
                Slot = slot,
                FireAt = this._time + MathfMaxZero(delay),
                Payload = payload,
            });
        }

        /// <summary>登记持续推进条目：每帧调用 onTick(deltaTime)，返回 false 自动移除。</summary>
        public void Track(XBattleFxKind kind, int slot, Func<float, bool> onTick)
        {
            if (onTick == null) return;
            this._items.Add(new XBattleFxItem { Kind = kind, Slot = slot, TickFn = onTick });
        }

        /// <summary>取消某槽位某类型条目（死亡/打断清理）；返回移除数。</summary>
        public int Cancel(XBattleFxKind kind, int slot)
        {
            int removed = 0;
            for (int i = this._items.Count - 1; i >= 0; i--)
            {
                if (this._items[i].Kind != kind || this._items[i].Slot != slot) continue;
                this._items.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        /// <summary>取消整类条目（如玩家死亡清空全部冲撞）；返回移除数。</summary>
        public int CancelKind(XBattleFxKind kind)
        {
            int removed = 0;
            for (int i = this._items.Count - 1; i >= 0; i--)
            {
                if (this._items[i].Kind != kind) continue;
                this._items.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        /// <summary>清空全部条目（战斗重置）。容器时间轴同步归零。</summary>
        public void Clear()
        {
            this._items.Clear();
            this._time = 0f;
        }

        /// <summary>按谓词查询条目是否存在（宿主状态判断用，如冲撞互斥）。</summary>
        public bool Any(XBattleFxKind kind, Func<object, bool> predicate)
        {
            for (int i = 0; i < this._items.Count; i++)
            {
                var item = this._items[i];
                if (item.Kind != kind) continue;
                if (predicate == null) return true;
                if (predicate(item.Payload)) return true;
            }
            return false;
        }

        /// <summary>遍历某类条目的载荷（战斗重置时销毁外部视图等收尾用）。</summary>
        public void ForEach(XBattleFxKind kind, Action<object> visit)
        {
            if (visit == null) return;
            for (int i = 0; i < this._items.Count; i++)
            {
                var item = this._items[i];
                if (item.Kind != kind) continue;
                visit(item.Payload);
            }
        }

        /// <summary>每帧推进：持续型调 TickFn（false 移除）；延迟型到期收集后统一 dispatch（帧内后段，与原语义一致）。</summary>
        public void Tick(float deltaTime, Action<XBattleFxItem> dispatch)
        {
            float dt = MathfMaxZero(deltaTime);
            this._time += dt;

            // 持续型推进（倒序遍历，onTick 内可能登记新条目——新条目本帧不推进）
            for (int i = this._items.Count - 1; i >= 0; i--)
            {
                var item = this._items[i];
                if (item.TickFn == null) continue;
                if (!item.TickFn(dt)) this._items.RemoveAt(i);
            }

            // 延迟型到期收集（副本表避免 dispatch 内 Schedule 影响遍历）
            this._expired.Clear();
            for (int i = this._items.Count - 1; i >= 0; i--)
            {
                var item = this._items[i];
                if (item.TickFn != null || item.FireAt > this._time) continue;
                this._expired.Add(item);
                this._items.RemoveAt(i);
            }
            // 先入先出（与原倒序 List 移除的触发顺序一致：最早登记的最先触发）
            for (int i = this._expired.Count - 1; i >= 0; i--)
            {
                if (dispatch != null) dispatch(this._expired[i]);
            }
            this._expired.Clear();
        }

        private static float MathfMaxZero(float v) { return v < 0f ? 0f : v; }
    }
}
