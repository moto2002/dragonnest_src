using NewFramework.Combat;

namespace GameUI.Battle
{
    /// <summary>受击表现样式（S7-4）：由样式判定器产出，宿主表现层按样式执行对应动画链。</summary>
    public enum XBattleHitStyle
    {
        /// <summary>不切受击链（霸体/动作占用/已有链时轻击不抢）。</summary>
        None = 0,
        /// <summary>方向硬直（front/left/right shiver；敌人侧含按方向恢复链）。</summary>
        Front = 1,
        /// <summary>翻滚大受击（地面翻滚链，无抛物线位移）。</summary>
        Roll = 2,
        /// <summary>浮空受击（knockback→bounce→down→getup 链 + 抛物线腾空）。</summary>
        Fly = 3,
    }

    /// <summary>
    /// 受击样式判定器（S7-4）：受击表现半的"选样式"知识统一收口。
    /// 原版 XHitData 优先（Hit_Fly/Hit_Roll/Height），缺数据时按伤害阈值/暴击近似；
    /// 纯决策不含执行（不播动画/不写位移），无 Unity 依赖，可单测。
    /// </summary>
    public static class XBattleHitStyleResolver
    {
        /// <summary>浮空上抛缺省高度（米，原 XHitData.Height 缺省兜底）。</summary>
        public const float DefaultFlyHeight = 0.5f;

        /// <summary>
        /// 玩家受击样式：原版 Hit 数据优先（Fly→浮空链带高度、Roll→翻滚链）；
        /// 霸体（StrickenMask 霸体/无敌）不切链返回 None；
        /// 无 Hit 数据时暴击重击→Fly、重击→Roll、轻击在动作占用或已有链时 None、否则 Front。
        /// </summary>
        public static XBattleHitStyle ResolvePlayer(bool armored, XHitData hit, bool isCritical, float damage,
                                                    float heavyThreshold, bool animBusy, bool chainActive,
                                                    out float flyHeight)
        {
            flyHeight = DefaultFlyHeight;
            if (armored) return XBattleHitStyle.None;
            if (hit != null)
            {
                if (hit.State == XBeHitState.Hit_Fly || hit.Height > 0f)
                {
                    // Height 缺省（0）兜底，输出可直接用于起链
                    if (hit.Height > 0f) flyHeight = hit.Height;
                    return XBattleHitStyle.Fly;
                }
                if (hit.State == XBeHitState.Hit_Roll) return XBattleHitStyle.Roll;
                return animBusy || chainActive ? XBattleHitStyle.None : XBattleHitStyle.Front;
            }
            if (isCritical && damage >= heavyThreshold) return XBattleHitStyle.Fly;
            if (damage >= heavyThreshold) return XBattleHitStyle.Roll;
            return animBusy || chainActive ? XBattleHitStyle.None : XBattleHitStyle.Front;
        }

        /// <summary>
        /// 敌人受击样式（普通怪攻击/旧 3 槽路径直接结算；玩家 6 槽技能路径延后由
        /// HandleResultHit 按原版 Hit 数据选，不走本判定）：破甲/暴击→Fly，
        /// 原版 Hit 数据 Fly/Roll 次之，重击→Roll，其余→Front。
        /// </summary>
        public static XBattleHitStyle ResolveEnemy(XHitData hit, bool broken, bool isCritical, float damage,
                                                   float heavyThreshold, out float flyHeight)
        {
            flyHeight = DefaultFlyHeight;
            if (broken || isCritical) return XBattleHitStyle.Fly;
            if (hit != null && (hit.State == XBeHitState.Hit_Fly || hit.Height > 0f))
            {
                flyHeight = hit.Height;
                return XBattleHitStyle.Fly;
            }
            if (hit != null && hit.State == XBeHitState.Hit_Roll) return XBattleHitStyle.Roll;
            if (damage >= heavyThreshold) return XBattleHitStyle.Roll;
            return XBattleHitStyle.Front;
        }
    }
}
