using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// 玩家受击链表现状态（S7-4）：fly/roll/front 三层链队列 + 浮空抛物线 + 原版 QTE 状态位，
    /// 原 GameUIFlow 的 _playerHitQueue/_playerFly* 四个散落字段的聚合。
    /// 纯状态容器：clip 播放/映射/回待机由宿主回调注入；浮空写模型根需要 Transform。
    /// 时间显式传入（now 参数），不直接读 Time.time，保证单测可注入。
    /// </summary>
    public sealed class XBattlePlayerHitChain
    {
        private readonly List<string> _queue = new List<string>();
        private bool _flyActive;
        private float _flyStart;
        private float _flyHeight;
        private float _flyAirTime;

        /// <summary>受击链进行中（QTE 接续/出招/移动门控查询用）。</summary>
        public bool Active => this._queue.Count > 0;

        /// <summary>当前段 clip 名（受击状态位判定用；空链返回 null）。</summary>
        public string CurrentClip => this._queue.Count > 0 ? this._queue[0] : null;

        /// <summary>浮空抛物线进行中。</summary>
        public bool FlyActive => this._flyActive;

        /// <summary>
        /// 起链：登记链段（宿主已按职业映射的 clip 名）与浮空参数。
        /// airTime：浮空链抛物线总时长（前两段 clip 时长和）；非浮空链传 0。
        /// </summary>
        public void Begin(string[] mappedChain, bool air, float flyHeight, float airTime, float now)
        {
            this._queue.Clear();
            if (mappedChain != null) this._queue.AddRange(mappedChain);
            this._flyActive = air;
            this._flyStart = now;
            this._flyHeight = flyHeight > 0f ? flyHeight : XBattleHitStyleResolver.DefaultFlyHeight;
            this._flyAirTime = airTime;
        }

        /// <summary>打断受击链（受身/冲刺起身）：清队列、停浮空、模型根归地（不动宿主忙标）。</summary>
        public void Break(Transform modelRoot)
        {
            this._queue.Clear();
            this._flyActive = false;
            if (modelRoot != null) modelRoot.localPosition = new Vector3(0f, 0f, 0f);
        }

        /// <summary>重置（战斗重置/复活重建）：清队列与浮空，不触碰模型。</summary>
        public void Reset()
        {
            this._queue.Clear();
            this._flyActive = false;
        }

        /// <summary>
        /// 推进链段：宿主每帧传入"当前动画是否在播"（IsPlaying），段播完切下段、链播完回调结束。
        /// playSegment(nextClip) 播下一段；onFinished 链完结（宿主回待机并清忙标）。
        /// 返回 true = 链占用了本帧的动画推进（宿主跳过普通技能动画收尾）。
        /// </summary>
        public bool TickAdvance(bool animPlaying, Action<string> playSegment, Action onFinished)
        {
            if (this._queue.Count == 0) return false;
            if (animPlaying) return true;
            this._queue.RemoveAt(0);
            if (this._queue.Count == 0) onFinished?.Invoke();
            else playSegment?.Invoke(this._queue[0]);
            return true;
        }

        /// <summary>
        /// 浮空抛物线：airTime 内模型根 y 正弦腾空（4h·k·(1-k)），落地归零并结束。
        /// now 为宿主传入的当前时间（Time.time）。
        /// </summary>
        public void TickFly(Transform modelRoot, float now)
        {
            if (!this._flyActive || modelRoot == null) return;
            float h;
            float el = now - this._flyStart;
            if (el < this._flyAirTime)
            {
                float k = el / this._flyAirTime;
                // 上抛高度取原版 XHitData.Height（缺省 0.5m）
                h = 4f * this._flyHeight * k * (1f - k);
            }
            else
            {
                this._flyActive = false;
                h = 0f;
            }
            modelRoot.localPosition = new Vector3(0f, h, 0f);
        }

        /// <summary>受击链当前段的原版 QTE 状态位（缺失/未知段返回 0）。</summary>
        public int QteStateMask()
        {
            return ClipQteState(this.CurrentClip);
        }

        /// <summary>受击链 clip 名 → 原版受击状态位（XQTEState 受击系列 1~10；缺失/未知返回 0）。</summary>
        public static int ClipQteState(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return 0;
            if (clip.EndsWith("_hit_fly_knockback")) return 1 << (int)XQTEState.HitFlyPresent;
            if (clip.EndsWith("_hit_fly_bounce")) return 1 << (int)XQTEState.HitFlyStraight;
            if (clip.EndsWith("_hit_fly_down")) return 1 << (int)XQTEState.HitFlyLand;
            if (clip.EndsWith("_hit_fly_getup")) return 1 << (int)XQTEState.HitFlyGetup;
            if (clip.EndsWith("_hit_roll_shiver")) return 1 << (int)XQTEState.HitRollPresent;
            if (clip.EndsWith("_hit_roll_back")) return 1 << (int)XQTEState.HitRollStraight;
            if (clip.EndsWith("_hit_roll_recover")) return 1 << (int)XQTEState.HitRollGetup;
            if (clip.EndsWith("_hit_front_shiver")) return 1 << (int)XQTEState.HitBackPresent;
            if (clip.EndsWith("_hit_front_back")) return 1 << (int)XQTEState.HitBackStraight;
            if (clip.EndsWith("_hit_front_recover")) return 1 << (int)XQTEState.HitBackGetup;
            return 0;
        }
    }
}
