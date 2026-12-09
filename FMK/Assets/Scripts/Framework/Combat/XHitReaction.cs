using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 受击反馈（P9-4.6）：给实体叠加"硬直 + 击退"状态。
    ///
    /// 职责边界：
    ///   - 只维护硬直计时与一次击退位移，不参与伤害计算（伤害仍由 XCombatSystem 结算）；
    ///   - 硬直期间业务应禁止该实体行动（敌人停止攻击、玩家打断施法）；
    ///   - 多次受击取较长硬直、位移按次累加，不做层数。
    /// </summary>
    public sealed class XHitReaction
    {
        private float _remaining;

        // 原版 Hit 位移（Present 段）：起点 + 方向 + 距离，按时间推进
        private bool _sliding;
        private Vector3 _slideStart;
        private Vector3 _slideDirection = Vector3.forward;
        private float _slideDistance;
        private float _slideDuration;
        private float _slideElapsed;

        public XCombatEntity Entity { get; }

        /// <summary>硬直时长（秒）。</summary>
        public float StaggerDuration { get; set; }

        /// <summary>每次受击的击退距离（米，水平方向）。</summary>
        public float KnockbackDistance { get; set; }

        public bool IsStaggered => this._remaining > 0f;

        public float Remaining => this._remaining;

        /// <summary>触发硬直：参数为受击实体与击退方向（已归一化）。</summary>
        public event Action<XCombatEntity, Vector3> OnStaggered;

        public XHitReaction(XCombatEntity entity, float staggerDuration = 0.25f, float knockbackDistance = 0.2f)
        {
            this.Entity = entity ?? throw new ArgumentNullException(nameof(entity));
            this.StaggerDuration = Mathf.Max(0f, staggerDuration);
            this.KnockbackDistance = Mathf.Max(0f, knockbackDistance);
        }

        /// <summary>
        /// 受击反馈：沿"受击者 → 远离攻击者"的水平方向击退，并刷新硬直。
        /// 死亡实体不再处理。
        /// </summary>
        public void Apply(Vector3 sourcePosition)
        {
            this.Apply(sourcePosition, 1f);
        }

        /// <summary>受击反馈（带硬直缩放：半霸体传 0.5）。</summary>
        public void Apply(Vector3 sourcePosition, float staggerScale)
        {
            if (this.Entity.IsDead) return;
            if (staggerScale < 0f) staggerScale = 0f;

            Vector3 direction = this.Entity.Position - sourcePosition;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 1e-5f ? direction.normalized : this.Entity.Forward;

            this.Entity.Position += direction * this.KnockbackDistance;
            this._remaining = Mathf.Max(this._remaining, this.StaggerDuration * staggerScale);
            this.OnStaggered?.Invoke(this.Entity, direction);
        }

        /// <summary>推进硬直计时。</summary>
        public void Tick(float deltaTime)
        {
            this.TickSlide(deltaTime);
            if (this._remaining <= 0f) return;
            this._remaining = Mathf.Max(0f, this._remaining - Mathf.Max(0f, deltaTime));
        }

        // ============================================================
        //  原版 Hit 位移（XHitData.Offset / Time_Present_Straight）
        // ============================================================

        public bool IsSliding => this._sliding;

        /// <summary>
        /// 按原版 XHitData 施加受击位移：水平方向沿"远离攻击者"，距离取 Offset，
        /// 时长取 Time_Present_Straight（推后阶段）；垂直上抛由表现层抛物线负责，
        /// 这里不改 y，避免与实体移动/落地逻辑互相覆盖。
        /// </summary>
        public void ApplyHit(Vector3 sourcePosition, XHitData hit, float staggerScale)
        {
            if (hit == null)
            {
                this.Apply(sourcePosition, staggerScale);
                return;
            }
            if (this.Entity.IsDead) return;
            if (staggerScale < 0f) staggerScale = 0f;

            Vector3 direction = this.Entity.Position - sourcePosition;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 1e-5f ? direction.normalized : this.Entity.Forward;
            // 原版 Random_Range：受击方向在 ±Random_Range（度）内随机偏移
            if (hit.Random_Range > 0f)
            {
                float yaw = UnityEngine.Random.Range(-hit.Random_Range, hit.Random_Range);
                direction = Quaternion.Euler(0f, yaw, 0f) * direction;
            }

            if (hit.Offset > 0f)
            {
                this._slideStart = this.Entity.Position;
                this._slideDirection = direction;
                this._slideDistance = hit.Offset;
                this._slideDuration = Mathf.Max(0.05f, hit.Time_Present_Straight);
                this._slideElapsed = 0f;
                this._sliding = true;
            }

            // 硬直覆盖原版"推后 + 倒地"两段；至少不少于宿主配置的硬直时长
            float original = hit.Time_Present_Straight + hit.Time_Hard_Straight;
            float duration = Mathf.Max(this.StaggerDuration * staggerScale, original * staggerScale);
            this._remaining = Mathf.Max(this._remaining, duration);
            this.OnStaggered?.Invoke(this.Entity, direction);
        }

        private void TickSlide(float deltaTime)
        {
            if (!this._sliding) return;
            this._slideElapsed += Mathf.Max(0f, deltaTime);
            float t = this._slideDuration > 0f ? Mathf.Clamp01(this._slideElapsed / this._slideDuration) : 1f;
            // 原版曲线资源（Curve_Forward/Side）未导出，取末端减速的近似曲线
            float eased = 1f - (1f - t) * (1f - t);
            Vector3 p = this._slideStart + this._slideDirection * (this._slideDistance * eased);
            p.y = this.Entity.Position.y;
            this.Entity.Position = p;
            if (t >= 1f) this._sliding = false;
        }


        /// <summary>立即清除硬直（战斗结束/复活）。</summary>
        public void Reset()
        {
            this._remaining = 0f;
            this._sliding = false;
        }
    }
}
