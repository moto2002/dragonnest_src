using System;
using UnityEngine;

namespace NewFramework.Combat
{
    /// <summary>
    /// 玩家经验/等级状态机（S3）：真实表经验需求、跨级、事件。
    /// 只做数值状态，不依赖场景；属性由 XPlayerGrowth 计算。
    /// </summary>
    public sealed class XPlayerProgression
    {
        private XPlayerGrowth _growth;

        public int Level { get; private set; } = 1;
        public long Exp { get; private set; }
        public int SkillPoints { get; private set; }
        public int ProfessionId { get; private set; }
        public long ExpToNext => _growth != null && _growth.Loaded ? _growth.ExpToNext(Level) : 0;
        public XGrowthValues Current => _growth != null && _growth.Loaded ? _growth.Evaluate(ProfessionId, Level) : default;

        public event Action<int, long, long> OnExpChanged;
        public event Action<int, int> OnLevelUp;

        public bool Init(XPlayerGrowth growth, int professionId, int level, long exp)
        {
            if (growth == null || !growth.Loaded) return false;
            _growth = growth;
            ProfessionId = professionId;
            Level = Mathf.Clamp(level, 1, XPlayerGrowth.MaxLevel);
            Exp = exp < 0L ? 0L : exp;
            SkillPoints = growth.SkillPointsAt(Level);

            while (Level < XPlayerGrowth.MaxLevel)
            {
                long need = growth.ExpToNext(Level);
                if (need <= 0L || Exp < need) break;
                Exp -= need;
                Level++;
                SkillPoints += growth.SkillPointGain(Level);
            }
            OnExpChanged?.Invoke(Level, Exp, ExpToNext);
            return true;
        }

        /// <summary>加经验，返回本次升级次数。</summary>
        public int AddExp(long amount)
        {
            if (_growth == null || !_growth.Loaded || amount <= 0L) return 0;
            Exp += amount;
            int gained = 0;
            while (Level < XPlayerGrowth.MaxLevel)
            {
                long need = _growth.ExpToNext(Level);
                if (need <= 0L || Exp < need) break;
                Exp -= need;
                Level++;
                SkillPoints += _growth.SkillPointGain(Level);
                gained++;
                OnLevelUp?.Invoke(Level - 1, Level);
            }
            OnExpChanged?.Invoke(Level, Exp, ExpToNext);
            return gained;
        }
    }
}
