using System;
using NewFramework.Combat;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// 战斗反馈深模块（P4-2）：输入一次已裁决的受击（ResolveResult 语义的 Request），
    /// 经 <see cref="XBattleHitStyleResolver"/> 选受击样式，派发到注入的表现后端（Ports）。
    ///
    /// 职责边界：
    ///   - 规则半（超甲吸收/破甲 Buff/仇恨累计/受击打断）留在宿主 HandleDamageResolved；
    ///   - 表现半（位移反应/闪白/受击链/受击特效/音效）全部经 Ports 落地——
    ///     生产后端接宿主表现方法，测试用假后端收集派发（验收：反馈链用假后端单测）。
    /// 玩家 6 槽技能路径（DeferToResult）：位移/受击链延后由 HandleResultHit 按原版 Hit
    /// 数据驱动，本模块只做闪白与音效。
    /// </summary>
    public sealed class XCombatFeedback
    {
        /// <summary>一次受击反馈的输入（宿主从 ResolveResult/裁决结果组装）。</summary>
        public sealed class Request
        {
            public Vector3 AttackerPosition;
            public Vector3 DefenderPosition;

            /// <summary>受击者槽位 id（= 敌人数组索引；玩家恒 0）。</summary>
            public int DefenderId;

            /// <summary>受击者模型根（受击特效 Follow 挂点，可空）。</summary>
            public Transform DefenderModel;

            public float Damage;
            public bool IsCritical;

            /// <summary>原版 Hit 数据（玩家受击路径携带；空 = 按伤害阈值/暴击近似）。</summary>
            public XHitData Hit;

            /// <summary>硬直缩放（半减 Endure 时 0.5）。</summary>
            public float StaggerScale = 1f;

            /// <summary>玩家霸体（StrickenMask 霸体/无敌）：保留施法动作，不切入受击链。</summary>
            public bool Armored;

            /// <summary>真版动画管线可用（_playerOriginalAnim + _playerAnimAdapter 就绪）。</summary>
            public bool AnimReady;

            /// <summary>动作占用（轻击不抢当前动作）。</summary>
            public bool AnimBusy;

            /// <summary>受击链播放中（同上）。</summary>
            public bool ChainActive;

            /// <summary>大受击翻滚阈值（伤害 ≥ 此值非暴击走 Roll）。</summary>
            public float HeavyHitThreshold;

            /// <summary>玩家 6 槽路径：位移/受击链延后由 HandleResultHit 驱动。</summary>
            public bool DeferToResult;

            /// <summary>超甲本次击破（敌人 Fly 优先级最高）。</summary>
            public bool JustBroken;

            /// <summary>受击音效名（宿主已解析家族回退；生产后端再查已加载态）。</summary>
            public string SndHit;
        }

        /// <summary>表现后端（宿主注入；全部可空 = no-op，测试用假后端收集派发）。</summary>
        public sealed class Ports
        {
            // ---------- 共用 ----------
            /// <summary>受击音效（名 + 受击位置；生产后端内查 IsLoaded）。</summary>
            public Action<string, Vector3> Sound;

            // ---------- 玩家受击 ----------
            /// <summary>原版 Hit 数据位移反应（距离/推后时长/随机角/硬直）。</summary>
            public Action<Vector3, XHitData, float> PlayerReactionHit;

            /// <summary>无 Hit 数据兜底位移反应。</summary>
            public Action<Vector3, float> PlayerReactionFallback;

            /// <summary>受击特效（XHitData.Fx）。</summary>
            public Action<XHitData, Vector3, Transform> HitFx;

            /// <summary>按样式起受击链（None 不派发；fly 带 flyHeight）。</summary>
            public Action<XBattleHitStyle, float> PlayerChain;

            /// <summary>无真版动画管线的旧 PlayBeHit 降级（含动作占用标记）。</summary>
            public Action PlayerBeHitFallback;

            // ---------- 敌人受击 ----------
            /// <summary>击退位移反应（玩家技能路径延后，不派发）。</summary>
            public Action<int, Vector3> EnemyReaction;

            /// <summary>受击闪白。</summary>
            public Action<int> FlashWhite;

            /// <summary>浮空链（knockDir = 受击者 - 攻击者，y 归零）。</summary>
            public Action<int, Vector3> EnemyFlyChain;

            /// <summary>翻滚链。</summary>
            public Action<int> EnemyRollChain;

            /// <summary>方向受击动画（front shiver 等）。</summary>
            public Action<int, Vector3> EnemyHitAnim;
        }

        /// <summary>玩家受击反馈：位移反应 → 特效 → 样式判定/受击链 → 音效。</summary>
        public static void PlayPlayerHit(Request r, Ports p)
        {
            if (r == null || p == null) return;

            // 原版 Hit 数据优先：位移距离/推后时长/随机角/硬直全部取自 XHitData
            if (r.Hit != null)
            {
                if (p.PlayerReactionHit != null) p.PlayerReactionHit(r.AttackerPosition, r.Hit, r.StaggerScale);
            }
            else
            {
                if (p.PlayerReactionFallback != null) p.PlayerReactionFallback(r.AttackerPosition, r.StaggerScale);
            }
            // 原版受击特效（XHitData.Fx）
            if (p.HitFx != null) p.HitFx(r.Hit, r.DefenderPosition, r.DefenderModel);

            // P9-4.34 玩家受击细分：只有重击才打断动作播受击链（轻击不抢动作）。
            if (r.Armored)
            {
                // 原版 StrickenMask 为霸体/无敌：保留施法动作，不切入受击链
            }
            else if (r.AnimReady)
            {
                var style = XBattleHitStyleResolver.ResolvePlayer(false, r.Hit, r.IsCritical, r.Damage,
                    r.HeavyHitThreshold, r.AnimBusy, r.ChainActive, out float flyHeight);
                if (p.PlayerChain != null) p.PlayerChain(style, flyHeight);
            }
            else
            {
                if (p.PlayerBeHitFallback != null) p.PlayerBeHitFallback();
            }
            // 玩家受击音效（P9-4.16）
            if (p.Sound != null) p.Sound(r.SndHit, r.DefenderPosition);
        }

        /// <summary>敌人受击反馈：击退反应 → 闪白 → 样式判定/受击链 → 音效。</summary>
        public static void PlayEnemyHit(Request r, Ports p)
        {
            if (r == null || p == null) return;

            // 玩家技能的位移/表现统一由 HandleResultHit 按原版 Hit 数据驱动，避免双重击退
            if (!r.DeferToResult && p.EnemyReaction != null) p.EnemyReaction(r.DefenderId, r.AttackerPosition);
            // 受击表现（P9-4.24/4.28）：暴击/破甲→浮空链；大伤→翻滚链；否则方向 shiver
            if (p.FlashWhite != null) p.FlashWhite(r.DefenderId);
            if (r.DeferToResult)
            {
                // 原版 Hit 数据驱动，见 HandleResultHit
                return;
            }

            var style = XBattleHitStyleResolver.ResolveEnemy(null, r.JustBroken, r.IsCritical, r.Damage,
                                                             r.HeavyHitThreshold, out _);
            switch (style)
            {
                case XBattleHitStyle.Fly:
                    if (p.EnemyFlyChain != null)
                    {
                        Vector3 knockDir = r.DefenderPosition - r.AttackerPosition;
                        knockDir.y = 0f;
                        p.EnemyFlyChain(r.DefenderId, knockDir);
                    }
                    break;
                case XBattleHitStyle.Roll:
                    if (p.EnemyRollChain != null) p.EnemyRollChain(r.DefenderId);
                    break;
                default:
                    if (p.EnemyHitAnim != null) p.EnemyHitAnim(r.DefenderId, r.AttackerPosition);
                    break;
            }

            // 家族受击音效（P9-4.25）
            if (p.Sound != null) p.Sound(r.SndHit, r.DefenderPosition);
        }
    }
}
