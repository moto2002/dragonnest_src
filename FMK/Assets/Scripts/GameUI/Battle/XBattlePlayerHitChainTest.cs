using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameUI.Battle
{
    /// <summary>S7-4 玩家受击链状态测试：起链/推进/打断/重置/QTE 状态位/浮空抛物线。</summary>
    public static class XBattlePlayerHitChainTest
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

        /// <summary>测试用临时对象销毁：编辑态用 DestroyImmediate，避免残留进场景。</summary>
        private static void DestroyTemp(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }

        private static readonly string[] FlyChain =
        {
            "Player_warrior_hit_fly_knockback", "Player_warrior_hit_fly_bounce",
            "Player_warrior_hit_fly_down", "Player_warrior_hit_fly_getup",
        };

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            // 1. 起链：登记队列、Active、当前段
            var chain = new XBattlePlayerHitChain();
            chain.Begin(FlyChain, false, 0f, 0f, 0f);
            Check(chain.Active && chain.CurrentClip == "Player_warrior_hit_fly_knockback" && !chain.FlyActive,
                  "起链后 Active 且当前段为首段");

            // 2. TickAdvance：动画播放中不推进但占用
            Check(chain.TickAdvance(true, null, null), "播放中占用不推进");
            Check(chain.CurrentClip == "Player_warrior_hit_fly_knockback", "播放中不切段");

            // 3. 段播完切下段
            var played = new List<string>();
            bool finished = false;
            chain.TickAdvance(false, c => played.Add(c), () => finished = true);
            Check(played.Count == 1 && played[0] == "Player_warrior_hit_fly_bounce" && !finished,
                  "段播完切下段");

            // 4. 链播完回调结束（末段移除时不再回调 playSegment）
            for (int i = 0; i < 3; i++) chain.TickAdvance(false, c => played.Add(c), () => finished = true);
            Check(finished && !chain.Active && chain.CurrentClip == null && played.Count == 3,
                  "链播完回调且队列清空");

            // 5. 空链 TickAdvance 返回 false（不占用）
            Check(!chain.TickAdvance(false, null, null), "空链不占用动画推进");

            // 6. QTE 状态位：全链段映射
            Check(XBattlePlayerHitChain.ClipQteState("x_warrior_hit_fly_knockback") == 1 << (int)XQTEState.HitFlyPresent,
                  "knockback → HitFlyPresent");
            Check(XBattlePlayerHitChain.ClipQteState("x_hit_roll_recover") == 1 << (int)XQTEState.HitRollGetup,
                  "roll_recover → HitRollGetup");
            Check(XBattlePlayerHitChain.ClipQteState("x_hit_front_shiver") == 1 << (int)XQTEState.HitBackPresent,
                  "front_shiver → HitBackPresent");
            Check(XBattlePlayerHitChain.ClipQteState("Player_warrior_idle") == 0, "未知 clip 返回 0");
            Check(XBattlePlayerHitChain.ClipQteState(null) == 0, "null 返回 0");
            chain.Begin(FlyChain, false, 0f, 0f, 0f);
            Check(chain.QteStateMask() == 1 << (int)XQTEState.HitFlyPresent, "QteStateMask 取当前段");

            // 7. Break：清队列停浮空、模型根归地
            var go = new GameObject("hitchain_test");
            go.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            chain.Begin(FlyChain, true, 1f, 2f, 0f);
            chain.Break(go.transform);
            Check(!chain.Active && !chain.FlyActive && go.transform.localPosition == Vector3.zero,
                  "Break 清队列浮空并归地");
            DestroyTemp(go);

            // 8. Reset：战斗重置清状态
            chain.Begin(FlyChain, true, 1f, 2f, 0f);
            chain.Reset();
            Check(!chain.Active && !chain.FlyActive, "Reset 清全部状态");

            // 9. 浮空抛物线：顶点 4h·k·(1-k)，落地归零并结束
            var go2 = new GameObject("hitchain_fly_test");
            chain.Begin(FlyChain, true, 0.5f, 2f, 0f);
            chain.TickFly(go2.transform, 1f); // k=0.5 顶点
            Check(Mathf.Abs(go2.transform.localPosition.y - 0.5f) < 0.001f, "抛物线顶点达高度上限");
            chain.TickFly(go2.transform, 2.5f); // 超时落地
            Check(!chain.FlyActive && go2.transform.localPosition == Vector3.zero, "airTime 结束落地归零");
            chain.TickFly(go2.transform, 3f); // 已结束不再写
            Check(go2.transform.localPosition == Vector3.zero, "结束后 TickFly 不再写入");
            DestroyTemp(go2);

            // 10. 非浮空链 TickFly 不动作（modelRoot null 也不抛）
            chain.Begin(FlyChain, false, 0f, 0f, 0f);
            chain.TickFly(null, 1f);
            Check(true, "非浮空/null 根安全");

            // 11. flyHeight 非正兜底
            chain.Begin(FlyChain, true, 0f, 2f, 0f);
            chain.TickFly(null, 1f);
            Check(true, "flyHeight 缺省兜底不抛");

            string result = "[S7-4] 玩家受击链测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
