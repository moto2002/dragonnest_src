using System.Collections.Generic;
using System.Text;
using NewFramework.Combat;

namespace GameUI.Battle
{
    /// <summary>
    /// 战斗表现上下文（S7 重构第 1 步）：一整场战斗的全部槽位视图集合，
    /// 取代原 GameUIFlow 中玩家/敌人两套平行数组的隐式索引对齐。
    ///
    /// 槽位约定：玩家视图 SlotIndex=-1；敌人视图 SlotIndex=实体 Id=宿主 _enemyEntities 索引。
    /// 构建期由宿主填充（CreateCombatEntities 建 Enemy、家族确定后填动画/音效），
    /// 校验通过后供表现层（后续 XBattlePresenter）只读消费。
    /// </summary>
    public sealed class XBattleViewContext
    {
        /// <summary>玩家视图（战斗中恒存在）。</summary>
        public XBattleActorView Player;

        /// <summary>敌人视图（槽位顺序 = 实体 Id；未生成的槽位 Entity 仍非空——宿主以 0 血死亡态占位）。</summary>
        public readonly List<XBattleActorView> Enemies = new List<XBattleActorView>();

        /// <summary>敌人槽位数。</summary>
        public int EnemyCount => this.Enemies.Count;

        /// <summary>按槽位序取敌人视图；越界返回 null。</summary>
        public XBattleActorView GetEnemy(int slot)
        {
            return slot >= 0 && slot < this.Enemies.Count ? this.Enemies[slot] : null;
        }

        /// <summary>
        /// 添加敌人视图（槽位序 = List 追加序）。要求与实体 Id 严格一致，
        /// 建议宿主按 Id 升序追加；构建完成后调用 <see cref="Validate"/>。
        /// </summary>
        public void AddEnemy(XBattleActorView view)
        {
            if (view != null) this.Enemies.Add(view);
        }

        /// <summary>
        /// 全量校验：玩家视图存在、所有视图实体非空、槽位与实体 Id 对齐。
        /// 通过返回 null，否则返回错误描述（可直连日志）。
        /// </summary>
        public string Validate()
        {
            if (this.Player == null) return "玩家视图缺失";
            string error = this.Player.Validate();
            if (error != null) return "玩家: " + error;
            if (!this.Player.IsPlayer) return "玩家视图 IsPlayer 未置位";

            for (int i = 0; i < this.Enemies.Count; i++)
            {
                var view = this.Enemies[i];
                if (view == null) return "敌人槽位 " + i + " 视图为空";
                error = view.Validate();
                if (error != null) return "敌人槽位 " + i + ": " + error;
                if (view.SlotIndex != i) return "敌人视图追加序 " + i + " 与 SlotIndex " + view.SlotIndex + " 不一致";
            }
            return null;
        }

        /// <summary>
        /// 绑定规则实体（开战时调用——实体晚于场景目标创建）：
        /// 玩家实体挂 Player，敌人按槽位序挂 Enemies。绑定后立即全量校验。
        /// </summary>
        /// <returns>校验错误描述；null = 通过。</returns>
        public string BindEntities(XCombatEntity player, IReadOnlyList<XCombatEntity> enemies)
        {
            if (this.Player != null) this.Player.Entity = player;
            for (int i = 0; i < this.Enemies.Count; i++)
            {
                var view = this.Enemies[i];
                if (view != null && enemies != null && i < enemies.Count)
                    view.Entity = enemies[i];
            }
            return this.Validate();
        }

        /// <summary>调试摘要（各槽位绑定状态一览）。</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append("player[").Append(this.Player != null && this.Player.ModelRoot != null ? "model" : "proc")
              .Append("]");
            for (int i = 0; i < this.Enemies.Count; i++)
            {
                var v = this.Enemies[i];
                sb.Append(" enemy").Append(i)
                  .Append("[").Append(v != null && v.ModelRoot != null ? "model" : "proc")
                  .Append(v != null && v.AnimPlayer != null ? ",anim" : "")
                  .Append(",fam=").Append(v != null ? v.FamilyIdx : -1)
                  .Append(v != null && v.Ranged ? ",ranged" : "")
                  .Append("]");
            }
            return sb.ToString();
        }
    }
}
