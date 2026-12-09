using System.Text;
using NewFramework.Combat;

namespace GameUI.Battle
{
    /// <summary>S7-4 受击样式判定器测试（纯 C#）：原版 Hit 数据优先、霸体、阈值、占用门控。</summary>
    public static class XBattleHitStyleResolverTest
    {
        private static int _pass;
        private static int _total;
        private static readonly StringBuilder Fails = new StringBuilder();

        private static void Check(bool cond, string label)
        {
            _total++;
            if (cond) _pass++;
            else Fails.AppendLine("FAIL: " + label);
        }

        private static XHitData Hit(XBeHitState state, float height)
        {
            return new XHitData { State = state, Height = height };
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            const float Heavy = 40f;

            // —— 玩家路径 ——
            float h;
            // 1. 霸体：一律 None（即使原版 Fly 数据）
            var style = XBattleHitStyleResolver.ResolvePlayer(true, Hit(XBeHitState.Hit_Fly, 1f), true, 999f, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.None && h == XBattleHitStyleResolver.DefaultFlyHeight, "玩家霸体不切链");

            // 2. 原版 Hit_Fly → Fly 并带高度（0 缺省兜底）
            style = XBattleHitStyleResolver.ResolvePlayer(false, Hit(XBeHitState.Hit_Fly, 0f), false, 0f, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Fly && h == XBattleHitStyleResolver.DefaultFlyHeight, "Hit_Fly 高度缺省兜底");
            style = XBattleHitStyleResolver.ResolvePlayer(false, Hit(XBeHitState.Hit_Back, 1.2f), false, 0f, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Fly && h == 1.2f, "Height>0 也判 Fly 并取高度");

            // 3. 原版 Hit_Roll → Roll
            style = XBattleHitStyleResolver.ResolvePlayer(false, Hit(XBeHitState.Hit_Roll, 0f), false, 0f, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Roll, "Hit_Roll 判 Roll");

            // 4. Hit_Back 轻击：忙/链中 None，空闲 Front
            var back = Hit(XBeHitState.Hit_Back, 0f);
            style = XBattleHitStyleResolver.ResolvePlayer(false, back, false, 0f, Heavy, true, false, out h);
            Check(style == XBattleHitStyle.None, "Hit_Back 忙时不切链");
            style = XBattleHitStyleResolver.ResolvePlayer(false, back, false, 0f, Heavy, false, true, out h);
            Check(style == XBattleHitStyle.None, "Hit_Back 已有链不切");
            style = XBattleHitStyleResolver.ResolvePlayer(false, back, false, 0f, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Front, "Hit_Back 空闲判 Front");

            // 5. 无 Hit 数据：暴击重击→Fly、重击→Roll、轻击空闲→Front
            style = XBattleHitStyleResolver.ResolvePlayer(false, null, true, Heavy, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Fly, "无数据暴击重击判 Fly");
            style = XBattleHitStyleResolver.ResolvePlayer(false, null, false, Heavy, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Roll, "无数据重击判 Roll");
            style = XBattleHitStyleResolver.ResolvePlayer(false, null, true, Heavy - 0.1f, Heavy, false, false, out h);
            Check(style == XBattleHitStyle.Front, "无数据暴击轻击且空闲判 Front（不够重击阈值）");
            style = XBattleHitStyleResolver.ResolvePlayer(false, null, true, Heavy - 0.1f, Heavy, true, false, out h);
            Check(style == XBattleHitStyle.None, "无数据暴击轻击但动作占用仍 None");

            // —— 敌人路径 ——
            // 6. 破甲/暴击 → Fly
            style = XBattleHitStyleResolver.ResolveEnemy(null, true, false, 0f, Heavy, out h);
            Check(style == XBattleHitStyle.Fly, "敌人破甲判 Fly");
            style = XBattleHitStyleResolver.ResolveEnemy(null, false, true, 0f, Heavy, out h);
            Check(style == XBattleHitStyle.Fly, "敌人暴击判 Fly");

            // 7. 原版数据 Fly/Roll
            style = XBattleHitStyleResolver.ResolveEnemy(Hit(XBeHitState.Hit_Fly, 0.8f), false, false, 0f, Heavy, out h);
            Check(style == XBattleHitStyle.Fly && h == 0.8f, "敌人 Hit_Fly 判 Fly 带高度");
            style = XBattleHitStyleResolver.ResolveEnemy(Hit(XBeHitState.Hit_Roll, 0f), false, false, 0f, Heavy, out h);
            Check(style == XBattleHitStyle.Roll, "敌人 Hit_Roll 判 Roll");

            // 8. 重击/轻击
            style = XBattleHitStyleResolver.ResolveEnemy(null, false, false, Heavy, Heavy, out h);
            Check(style == XBattleHitStyle.Roll, "敌人重击判 Roll");
            style = XBattleHitStyleResolver.ResolveEnemy(null, false, false, Heavy - 1f, Heavy, out h);
            Check(style == XBattleHitStyle.Front, "敌人轻击判 Front");

            // 9. 破甲优先于数据 Roll（破甲走浮空）
            style = XBattleHitStyleResolver.ResolveEnemy(Hit(XBeHitState.Hit_Roll, 0f), true, false, 0f, Heavy, out h);
            Check(style == XBattleHitStyle.Fly, "敌人破甲优先于 Hit_Roll");

            string result = "[S7-4] 受击样式判定测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
