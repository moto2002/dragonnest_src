using UnityEngine;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// 动画播放抽象（P9-4.11）。表现层只接受「播放剪辑 / 时间对齐 / 相位切换」指令，
    /// 不反向驱动伤害；没有动画资源时实现方返回 false 并告警，战斗逻辑照常运行。
    /// </summary>
    public interface IXAnimationPlayer
    {
        /// <summary>当前剪辑名（无则为空）。</summary>
        string CurrentClip { get; }

        bool IsPlaying { get; }

        /// <summary>当前播放速度倍率。</summary>
        float Speed { get; }

        /// <summary>从指定剪辑起点播放。</summary>
        bool Play(string clip, float fade = 0.1f, float speed = 1f);

        /// <summary>从剪辑的归一化时间点播放（0..1，用于技能时间轴对齐）。</summary>
        bool PlayAt(string clip, float normalizedTime, float speed = 1f);

        /// <summary>调整播放速度（受 AttackSpeed 影响）。</summary>
        void SetSpeed(float speed);

        void Stop();
    }

    /// <summary>动画与技能时间的对齐规则。</summary>
    public static class XAnimationAlignment
    {
        /// <summary>
        /// 播放速度 = 剪辑时长 / 技能段时长 × AttackSpeed。
        /// 剪辑或段时长缺失时退化为 AttackSpeed，保证不会出现 0 速度。
        /// </summary>
        public static float MatchSpeed(float clipLength, float segmentDuration, float attackSpeed = 1f)
        {
            float atk = attackSpeed > 0f ? attackSpeed : 1f;
            if (clipLength <= 0f || segmentDuration <= 0f) return atk;
            return clipLength / segmentDuration * atk;
        }

        /// <summary>技能已进行时间 → 剪辑归一化时间（0..1）。</summary>
        public static float NormalizedTime(float elapsed, float segmentDuration)
        {
            if (segmentDuration <= 0f) return 0f;
            return Mathf.Clamp01(elapsed / segmentDuration);
        }
    }

    /// <summary>各状态使用的剪辑名（可在业务侧替换）。</summary>
    public sealed class XAnimationClips
    {
        public string Idle = "Idle";
        public string Move = "Move";

        public string HitFront = "Hit_Back_Front";
        public string HitLeft = "Hit_Back_Left";
        public string HitRight = "Hit_Back_Right";

        public string GetBeHitClip(XBeHitState_Animation animation)
        {
            switch (animation)
            {
                case XBeHitState_Animation.Hit_Back_Left:
                    return this.HitLeft;
                case XBeHitState_Animation.Hit_Back_Right:
                    return this.HitRight;
                default:
                    return this.HitFront;
            }
        }
    }

    /// <summary>动画状态：待机 / 移动 / 技能 / 受击。</summary>
    public enum XAnimationState
    {
        None = 0,
        Idle,
        Move,
        Skill,
        BeHit,
    }

    /// <summary>
    /// 动画状态控制器（纯 C#，可单测）：把技能段、受击相位、待机/移动切换
    /// 翻译成对 <see cref="IXAnimationPlayer"/> 的播放指令。
    /// </summary>
    public sealed class XAnimationStateController
    {
        private readonly IXAnimationPlayer _player;
        private readonly XAnimationClips _clips;

        public XAnimationState State { get; private set; } = XAnimationState.None;

        public string LastClip { get; private set; }

        public float LastSpeed { get; private set; } = 1f;

        public float LastNormalizedTime { get; private set; }

        public bool LastPlaySucceeded { get; private set; }

        public XAnimationStateController(IXAnimationPlayer player, XAnimationClips clips = null)
        {
            this._player = player;
            this._clips = clips ?? new XAnimationClips();
        }

        /// <summary>技能动作：按剪辑长度/段时长/攻速对齐后从对应时间点播放。</summary>
        public bool PlaySkill(string clip, float clipLength, float elapsed,
                              float segmentDuration, float attackSpeed = 1f)
        {
            this.State = XAnimationState.Skill;
            this.LastClip = clip;
            this.LastSpeed = XAnimationAlignment.MatchSpeed(clipLength, segmentDuration, attackSpeed);
            this.LastNormalizedTime = XAnimationAlignment.NormalizedTime(elapsed, segmentDuration);
            this.LastPlaySucceeded = this._player != null
                && this._player.PlayAt(clip, this.LastNormalizedTime, this.LastSpeed);
            return this.LastPlaySucceeded;
        }

        /// <summary>受击动作：按受击方向切换 Front/Left/Right。</summary>
        public bool PlayBeHit(XBeHitState_Animation animation)
        {
            string clip = this._clips.GetBeHitClip(animation);
            this.State = XAnimationState.BeHit;
            this.LastClip = clip;
            this.LastSpeed = 1f;
            this.LastNormalizedTime = 0f;
            this.LastPlaySucceeded = this._player != null && this._player.Play(clip, 0.05f, 1f);
            return this.LastPlaySucceeded;
        }

        /// <summary>待机 / 移动动作切换（同状态不重复播放）。</summary>
        public bool PlayLocomotion(bool moving)
        {
            XAnimationState target = moving ? XAnimationState.Move : XAnimationState.Idle;
            if (this.State == target && this.LastPlaySucceeded) return true;

            string clip = moving ? this._clips.Move : this._clips.Idle;
            this.State = target;
            this.LastClip = clip;
            this.LastSpeed = 1f;
            this.LastNormalizedTime = 0f;
            this.LastPlaySucceeded = this._player != null && this._player.Play(clip, 0.15f, 1f);
            return this.LastPlaySucceeded;
        }

        public void Stop()
        {
            this._player?.Stop();
            this.State = XAnimationState.None;
        }
    }
}
