using System.Text;
using NewFramework.Combat;
using NewFramework.OriginalRes;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// S7-1 战斗表现视图上下文测试（纯 C#，无 Unity 对象依赖）：
    /// 槽位绑定校验、容器对齐校验、存取边界、调试摘要。
    /// </summary>
    public static class XBattleViewContextTest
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

        private static XBattleActorView MakeView(int slot, bool isPlayer)
        {
            var entity = new XCombatEntity(isPlayer ? 0 : slot, isPlayer ? "Player" : "Enemy" + slot, isPlayer ? 0 : 1);
            return new XBattleActorView { SlotIndex = slot, Entity = entity, IsPlayer = isPlayer };
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // 1. ActorView：实体缺失 → 校验报错
            var noEntity = new XBattleActorView { SlotIndex = 0, Entity = null };
            Check(noEntity.Validate() != null, "实体为空应校验失败");

            // 2. ActorView：敌人槽位与实体 Id 对齐
            var enemy = MakeView(2, false);
            Check(enemy.Validate() == null, "敌人槽位对齐应通过");
            enemy.SlotIndex = 3;
            Check(enemy.Validate() != null, "敌人槽位错位应校验失败");
            Check(enemy.Validate().Contains("不对齐"), "错位错误描述包含不对齐");

            // 3. ActorView：玩家跳过 Id 对齐校验（SlotIndex=-1 恒定）
            var player = MakeView(0, true);
            player.SlotIndex = -1;
            Check(player.Validate() == null, "玩家视图不做 Id 对齐校验");
            Check(player.IsPlayer, "玩家标记保留");

            // 4. Context：玩家视图缺失
            var ctx = new XBattleViewContext();
            Check(ctx.Validate() != null, "玩家视图缺失应校验失败");
            Check(ctx.Validate().Contains("玩家"), "缺失错误指向玩家视图");

            // 5. Context：玩家未置 IsPlayer
            ctx.Player = new XBattleActorView { SlotIndex = -1, Entity = new XCombatEntity(0, "P", 0) };
            Check(ctx.Validate() != null, "未置 IsPlayer 应校验失败");
            ctx.Player.IsPlayer = true;
            Check(ctx.Validate() == null, "仅玩家时校验通过");

            // 6. Context：敌人追加序与槽位一致性
            for (int i = 0; i < 3; i++)
            {
                var v = MakeView(i, false);
                v.FamilyIdx = i;
                ctx.AddEnemy(v);
            }
            Check(ctx.Validate() == null, "3 敌人按序追加校验通过");
            Check(ctx.EnemyCount == 3, "敌人计数");

            // 7. Context：错序追加被校验拦截
            ctx.Enemies[1].SlotIndex = 9;
            Check(ctx.Validate() != null, "追加序与 SlotIndex 不一致应失败");
            ctx.Enemies[1].SlotIndex = 1;
            Check(ctx.Validate() == null, "修正后恢复通过");

            // 8. GetEnemy 边界
            Check(ctx.GetEnemy(0) == ctx.Enemies[0], "按槽位取视图");
            Check(ctx.GetEnemy(-1) == null, "负槽位返回 null");
            Check(ctx.GetEnemy(3) == null, "越界槽位返回 null");

            // 9. 运行态预留字段可独立赋值（浮空聚合）
            var flyView = ctx.GetEnemy(2);
            flyView.Fly = new XActorFlyState { Height = 0.5f, Air = true };
            Check(flyView.Fly != null && flyView.Fly.Air, "浮空状态聚合挂接");
            flyView.Fly = null;
            Check(flyView.Fly == null, "浮空状态可清空（不在浮空）");

            // 10. Describe 输出包含槽位与家族信息
            ctx.Enemies[0].AnimPlayer = new FakeAnimPlayer();
            string desc = ctx.Describe();
            Check(desc.Contains("player[proc]") && desc.Contains("enemy0[proc,anim,fam=0]"), "Describe 摘要格式");

            string result = "[S7-1] 战斗视图上下文测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        /// <summary>最小 IXClipAnimPlayer 桩（仅验证视图可挂播放器引用）。</summary>
        private sealed class FakeAnimPlayer : IXClipAnimPlayer
        {
            public bool IsPlaying { get { return false; } }
            public float Speed { get { return 1f; } }
            public float Duration { get { return 0f; } }
            public bool HasClip(string clip) { return false; }
            public bool Play(string clip, bool loop = false, float speed = 1f) { return false; }
            public bool PlayAt(string clip, float normalizedTime, float speed = 1f) { return false; }
            public void SetSpeed(float speed) { }
            public void Stop() { }
        }
    }
}
