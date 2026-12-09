using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>MP 池（S3）：上限/当前/消耗/按秒回复。</summary>
    public sealed class XManaPool
    {
        public float Max { get; private set; }
        public float Current { get; private set; }
        public float RegenPerSecond { get; private set; }

        public void SetMax(float max, bool refill)
        {
            Max = Mathf.Max(0f, max);
            RegenPerSecond = Max * 0.03f;
            if (refill) Current = Max;
            else Current = Mathf.Min(Current, Max);
        }

        public void SetCurrent(float value)
        {
            Current = Mathf.Clamp(value, 0f, Max);
        }

        public bool TrySpend(float cost)
        {
            if (cost <= 0f) return true;
            if (Current + 0.0001f < cost) return false;
            Current = Mathf.Max(0f, Current - cost);
            return true;
        }

        public void Refill()
        {
            Current = Max;
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || Max <= 0f) return;
            Current = Mathf.Min(Max, Current + RegenPerSecond * deltaTime);
        }

        /// <summary>技能默认 MP 消耗：普攻 0 / 主动 25 / 增益 15 / 被动 0。</summary>
        public static float DefaultCost(SkillCategory category)
        {
            switch (category)
            {
                case SkillCategory.Arts: return 25f;
                case SkillCategory.Buff: return 15f;
                default: return 0f;
            }
        }
    }
}
