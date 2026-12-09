using System.Collections.Generic;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// 战斗 HUD 刷新（S7-5）：左下玩家状态 / 顶部目标条 / 击杀进度 / 左上小地图，
    /// 原 GameUIFlow.UpdateBattleHud 的刷新逻辑迁入，宿主只提供数据快照。
    /// </summary>
    public static class XBattleHudPresenter
    {
        /// <summary>小地图敌人红点上限（HUD 内部也会截断，这里先按上限收集）。</summary>
        public const int MinimapEnemyLimit = 8;

        /// <summary>
        /// 刷新战斗 HUD：玩家状态 + 目标条 + 击杀进度 + 小地图。
        /// minimapBuffer 由宿主复用（避免每帧分配），本方法先清空再填充。
        /// </summary>
        public static void RefreshBattleHud(XBattleFeedbackUI hud, XCombatEntity player, float mp, float maxMp,
                                            XCombatEntity target, string targetLabel, int kills, int killTarget,
                                            XCombatEntity[] enemies, List<Vector3> minimapBuffer)
        {
            if (hud == null || player == null) return;

            hud.SetPlayerStatus(player.CurrentHp, player.MaxHp, mp, maxMp, player.Level);
            if (target != null) hud.SetTargetInfo(targetLabel, target.CurrentHp, target.MaxHp);
            hud.SetKillProgress(kills, killTarget);

            if (minimapBuffer != null)
            {
                minimapBuffer.Clear();
                if (enemies != null)
                {
                    for (int i = 0; i < enemies.Length && minimapBuffer.Count < MinimapEnemyLimit; i++)
                    {
                        XCombatEntity enemy = enemies[i];
                        if (enemy != null && enemy.CurrentHp > 0f) minimapBuffer.Add(enemy.Position);
                    }
                }
                hud.SetMinimap(player.Position, player.Forward, minimapBuffer);
            }
        }

        /// <summary>敌人家族中文名（顶部目标条展示）。</summary>
        public static string EnemyFamilyDisplayName(string familyKey)
        {
            switch (familyKey)
            {
                case "goblin": return "哥布林";
                case "hopgoblin": return "跳跳哥布林";
                case "koboldwarrior": return "狗头人战士";
                case "koboldarcher": return "狗头人弓箭手";
                case "orc": return "兽人";
                default: return string.IsNullOrEmpty(familyKey) ? "目标" : familyKey;
            }
        }
    }
}
