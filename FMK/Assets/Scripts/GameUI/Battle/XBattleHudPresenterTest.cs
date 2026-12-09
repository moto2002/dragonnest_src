using System.Text;

namespace GameUI.Battle
{
    /// <summary>S7-5 战斗 HUD 表现测试（纯 C#）：家族中文名映射（迁移自宿主，防回归）。</summary>
    public static class XBattleHudPresenterTest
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

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            Check(XBattleHudPresenter.EnemyFamilyDisplayName("goblin") == "哥布林", "goblin 中文名");
            Check(XBattleHudPresenter.EnemyFamilyDisplayName("hopgoblin") == "跳跳哥布林", "hopgoblin 中文名");
            Check(XBattleHudPresenter.EnemyFamilyDisplayName("koboldwarrior") == "狗头人战士", "koboldwarrior 中文名");
            Check(XBattleHudPresenter.EnemyFamilyDisplayName("koboldarcher") == "狗头人弓箭手", "koboldarcher 中文名");
            Check(XBattleHudPresenter.EnemyFamilyDisplayName("orc") == "兽人", "orc 中文名");
            Check(XBattleHudPresenter.EnemyFamilyDisplayName("unknown_key") == "unknown_key", "未知家族回退原名");
            Check(XBattleHudPresenter.EnemyFamilyDisplayName(null) == "目标", "空家族回退目标");
            Check(XBattleHudPresenter.MinimapEnemyLimit == 8, "小地图红点上限 8");

            string result = "[S7-5] 战斗 HUD 表现测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
