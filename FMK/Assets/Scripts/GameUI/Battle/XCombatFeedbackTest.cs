using System.Collections.Generic;
using System.Text;
using NewFramework.Combat;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>
    /// P4-2：战斗反馈深模块自测（纯 C#，假后端收集派发）。
    /// 验证 ResolveResult 语义的受击输入 → 样式判定（XBattleHitStyleResolver）→ 表现后端派发：
    /// 玩家（Hit 数据位移/霸体跳链/样式链/降级路径）、敌人（延后路径/破甲暴击浮空/重击翻滚/方向受击）。
    /// 调用：GameUI.Battle.XCombatFeedbackTest.RunAll()
    /// </summary>
    public static class XCombatFeedbackTest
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

        /// <summary>假后端：按通道收集派发记录（组合 Ports，委托指向记录器）。</summary>
        private sealed class FakePorts
        {
            public readonly XCombatFeedback.Ports Ports = new XCombatFeedback.Ports();
            public readonly List<string> Log = new List<string>();

            public FakePorts()
            {
                Ports.PlayerReactionHit = (pos, hit, scale) => Log.Add("playerReactionHit:" + (hit != null) + ":" + scale.ToString("0.0"));
                Ports.PlayerReactionFallback = (pos, scale) => Log.Add("playerReactionFallback:" + scale.ToString("0.0"));
                Ports.HitFx = (hit, pos, model) => Log.Add("hitFx:" + (hit != null));
                Ports.PlayerChain = (style, height) => Log.Add("playerChain:" + style + ":" + height.ToString("0.00"));
                Ports.PlayerBeHitFallback = () => Log.Add("playerBeHitFallback");
                Ports.EnemyReaction = (id, pos) => Log.Add("enemyReaction:" + id);
                Ports.FlashWhite = id => Log.Add("flashWhite:" + id);
                Ports.EnemyFlyChain = (id, dir) => Log.Add("enemyFly:" + id + ":y" + dir.y.ToString("0.00"));
                Ports.EnemyRollChain = id => Log.Add("enemyRoll:" + id);
                Ports.EnemyHitAnim = (id, pos) => Log.Add("enemyHitAnim:" + id);
                Ports.Sound = (name, pos) => Log.Add("sound:" + name);
            }

            public bool Has(string prefix)
            {
                for (int i = 0; i < Log.Count; i++)
                    if (Log[i].StartsWith(prefix)) return true;
                return false;
            }
        }

        private static XCombatFeedback.Request PlayerReq()
        {
            return new XCombatFeedback.Request
            {
                AttackerPosition = new Vector3(1f, 0f, 1f),
                DefenderPosition = new Vector3(0f, 0f, 0f),
                DefenderId = 0,
                Damage = 10f,
                IsCritical = false,
                StaggerScale = 1f,
                AnimReady = true,
                HeavyHitThreshold = 40f,
                SndHit = "snd_player_hit",
            };
        }

        private static XCombatFeedback.Request EnemyReq()
        {
            return new XCombatFeedback.Request
            {
                AttackerPosition = new Vector3(1f, 0f, 0f),
                DefenderPosition = new Vector3(0f, 0f, 0f),
                DefenderId = 2,
                Damage = 10f,
                IsCritical = false,
                HeavyHitThreshold = 40f,
                SndHit = "snd_enemy_hit",
            };
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // ---------- 玩家：原版 Hit 数据路径 ----------
            FakePorts p1 = new FakePorts();
            var req = PlayerReq();
            req.Hit = new XHitData();
            XCombatFeedback.PlayPlayerHit(req, p1.Ports);
            Check(p1.Has("playerReactionHit:True:1.0"), "玩家原版 Hit 位移反应");
            Check(p1.Has("hitFx:True"), "玩家受击特效派发");
            Check(p1.Has("playerChain:Front:0.50"), "Hit 普通态 → Front 链");
            Check(p1.Has("sound:snd_player_hit"), "玩家受击音效派发");

            // ---------- 玩家：无 Hit 数据兜底 + 轻击占用 ----------
            FakePorts p2 = new FakePorts();
            req = PlayerReq();
            req.AnimBusy = true;
            XCombatFeedback.PlayPlayerHit(req, p2.Ports);
            Check(p2.Has("playerReactionFallback:1.0"), "无 Hit 数据兜底位移反应");
            Check(p2.Has("playerChain:None:0.50"), "轻击动作占用 → None 不抢链");

            // ---------- 玩家：暴击重击 → Fly / 重击 → Roll / 霸体 → 不派发链 ----------
            FakePorts p3 = new FakePorts();
            req = PlayerReq();
            req.IsCritical = true;
            req.Damage = 60f;
            XCombatFeedback.PlayPlayerHit(req, p3.Ports);
            Check(p3.Has("playerChain:Fly:" + XBattleHitStyleResolver.DefaultFlyHeight.ToString("0.00")), "暴击重击 → Fly 链");

            FakePorts p4 = new FakePorts();
            req = PlayerReq();
            req.Damage = 45f;
            XCombatFeedback.PlayPlayerHit(req, p4.Ports);
            Check(p4.Has("playerChain:Roll:0.50"), "重击 → Roll 链");

            FakePorts p5 = new FakePorts();
            req = PlayerReq();
            req.Armored = true;
            req.Hit = new XHitData();
            XCombatFeedback.PlayPlayerHit(req, p5.Ports);
            Check(!p5.Has("playerChain"), "霸体不派发受击链");
            Check(p5.Has("playerReactionHit:True"), "霸体仍有位移反应");

            // ---------- 玩家：无真版动画管线 → 旧 PlayBeHit 降级 ----------
            FakePorts p6 = new FakePorts();
            req = PlayerReq();
            req.AnimReady = false;
            XCombatFeedback.PlayPlayerHit(req, p6.Ports);
            Check(p6.Has("playerBeHitFallback"), "无动画管线走 PlayBeHit 降级");
            Check(!p6.Has("playerChain"), "降级路径不起受击链");

            // ---------- 敌人：普通攻击路径（非延后） ----------
            FakePorts e1 = new FakePorts();
            XCombatFeedback.PlayEnemyHit(EnemyReq(), e1.Ports);
            Check(e1.Has("enemyReaction:2"), "敌人击退反应派发");
            Check(e1.Has("flashWhite:2"), "敌人闪白派发");
            Check(e1.Has("enemyHitAnim:2"), "轻击 → 方向受击动画");
            Check(e1.Has("sound:snd_enemy_hit"), "家族受击音效派发");
            Check(!e1.Has("enemyFly") && !e1.Has("enemyRoll"), "轻击不起浮空/翻滚链");

            // ---------- 敌人：延后路径（玩家 6 槽） ----------
            FakePorts e2 = new FakePorts();
            req = EnemyReq();
            req.DeferToResult = true;
            XCombatFeedback.PlayEnemyHit(req, e2.Ports);
            Check(!e2.Has("enemyReaction"), "延后路径不派发击退反应");
            Check(!e2.Has("enemyHitAnim") && !e2.Has("enemyFly") && !e2.Has("enemyRoll"), "延后路径不选样式");
            Check(e2.Has("flashWhite:2"), "延后路径仍闪白");
            Check(!e2.Has("sound:"), "延后路径不播受击音效（音效由 HandleResultHit 原版 Hit Audio 驱动）");

            // ---------- 敌人：破甲/暴击 → Fly（knockDir.y 归零）/ 重击 → Roll ----------
            FakePorts e3 = new FakePorts();
            req = EnemyReq();
            req.JustBroken = true;
            XCombatFeedback.PlayEnemyHit(req, e3.Ports);
            Check(e3.Has("enemyFly:2:y0.00"), "破甲 → 浮空链（击退方向 y=0）");

            FakePorts e4 = new FakePorts();
            req = EnemyReq();
            req.IsCritical = true;
            XCombatFeedback.PlayEnemyHit(req, e4.Ports);
            Check(e4.Has("enemyFly:2:y0.00"), "暴击 → 浮空链");

            FakePorts e5 = new FakePorts();
            req = EnemyReq();
            req.Damage = 45f;
            XCombatFeedback.PlayEnemyHit(req, e5.Ports);
            Check(e5.Has("enemyRoll:2"), "重击 → 翻滚链");

            string result = "[P4-2] 战斗反馈测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
