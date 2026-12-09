using System.Collections.Generic;
using System.Text;

namespace GameUI.Battle
{
    /// <summary>
    /// S7-3 战斗表现统一时间轴测试（纯 C#）：延迟触发、持续推进、取消、清空、查询、触发顺序。
    /// </summary>
    public static class XBattleFxTimelinesTest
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

            // 1. 延迟触发：到期前不派发，到期后派发一次
            var tl = new XBattleFxTimelines();
            var fired = new List<string>();
            tl.Schedule(XBattleFxKind.EliteWarning, 0, 2f, "warn0");
            tl.Tick(1f, it => fired.Add((string)it.Payload));
            Check(fired.Count == 0 && tl.Count == 1, "延迟未到不派发");
            tl.Tick(1f, it => fired.Add((string)it.Payload));
            Check(fired.Count == 1 && fired[0] == "warn0" && tl.Count == 0, "延迟到期派发一次");

            // 2. 触发顺序：先登记先触发（与原倒序 List 移除语义一致）
            var tl2 = new XBattleFxTimelines();
            var order = new List<string>();
            tl2.Schedule(XBattleFxKind.SkillFx, -1, 1f, "a");
            tl2.Schedule(XBattleFxKind.SkillFx, -1, 0.5f, "b");
            tl2.Tick(1f, it => order.Add((string)it.Payload));
            Check(order.Count == 2 && order[0] == "a" && order[1] == "b", "同帧到期按登记序触发");

            // 3. 持续推进：onTick 每帧调用，false 自动移除
            var tl3 = new XBattleFxTimelines();
            int ticks = 0;
            tl3.Track(XBattleFxKind.EnemyDash, 1, dt => { ticks += 1; return ticks < 3; });
            tl3.Tick(0.1f, null);
            tl3.Tick(0.1f, null);
            Check(tl3.Count == 1 && ticks == 2, "持续条目每帧推进且未完成不移除");
            tl3.Tick(0.1f, null);
            Check(tl3.Count == 0 && ticks == 3, "onTick 返回 false 后移除");

            // 4. Cancel：按槽位取消指定类型
            var tl4 = new XBattleFxTimelines();
            tl4.Schedule(XBattleFxKind.EliteWarning, 0, 1f, "w0");
            tl4.Schedule(XBattleFxKind.EliteWarning, 1, 1f, "w1");
            tl4.Track(XBattleFxKind.EnemyDash, 0, dt => true);
            Check(tl4.Cancel(XBattleFxKind.EliteWarning, 0) == 1, "按类型+槽位取消");
            Check(tl4.Count == 2, "其它槽位/类型保留");
            Check(tl4.Cancel(XBattleFxKind.EliteWarning, 9) == 0, "取消不存在条目返回 0");

            // 5. CancelKind：整类取消
            var tl5 = new XBattleFxTimelines();
            tl5.Track(XBattleFxKind.EnemyDash, 0, dt => true);
            tl5.Track(XBattleFxKind.EnemyDash, 1, dt => true);
            tl5.Schedule(XBattleFxKind.SkillHit, -1, 1f, "hit");
            Check(tl5.CancelKind(XBattleFxKind.EnemyDash) == 2, "整类取消持续条目");
            Check(tl5.Count == 1, "其它类型保留");

            // 6. Any：谓词查询（冲撞互斥判断）
            var tl6 = new XBattleFxTimelines();
            tl6.Track(XBattleFxKind.EnemyDash, 2, dt => true);
            Check(tl6.Any(XBattleFxKind.EnemyDash, null), "无条件 Any");
            Check(!tl6.Any(XBattleFxKind.EnemyArrow, null), "类型不匹配 Any=false");
            Check(tl6.Any(XBattleFxKind.EnemyDash, o => o == null), "谓词查询（持续条目 Payload=null）");

            // 7. Clear：清空并归零时间轴（重开后延迟从零起算）
            var tl7 = new XBattleFxTimelines();
            tl7.Schedule(XBattleFxKind.SkillFx, -1, 0.2f, "pending");
            tl7.Tick(1f, null);
            tl7.Clear();
            var fired7 = new List<string>();
            tl7.Schedule(XBattleFxKind.SkillFx, -1, 0.3f, "fresh");
            tl7.Tick(0.2f, it => fired7.Add((string)it.Payload));
            Check(fired7.Count == 0 && tl7.Count == 1, "Clear 后时间轴归零");

            // 8. 负延迟钳零：Schedule 负 delay 立即到期
            var tl8 = new XBattleFxTimelines();
            tl8.Schedule(XBattleFxKind.SkillHit, -1, -1f, "now");
            var fired8 = new List<string>();
            tl8.Tick(0f, it => fired8.Add((string)it.Payload));
            Check(fired8.Count == 1, "负延迟立即触发");

            // 9. ForEach：遍历指定类型条目载荷（战斗重置销毁外部视图用），其它类型不访问
            var tl9 = new XBattleFxTimelines();
            tl9.Schedule(XBattleFxKind.EnemyArrow, 0, 1f, "arrow0");
            tl9.Schedule(XBattleFxKind.EnemyArrow, 1, 1f, "arrow1");
            tl9.Schedule(XBattleFxKind.SkillFx, -1, 1f, "fx");
            var seen = new List<string>();
            tl9.ForEach(XBattleFxKind.EnemyArrow, o => seen.Add((string)o));
            Check(seen.Count == 2 && seen[0] == "arrow0" && seen[1] == "arrow1", "ForEach 遍历指定类型载荷");
            Check(tl9.Count == 3, "ForEach 不移除条目");

            string result = "[S7-3] 战斗表现时间轴测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
