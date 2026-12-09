using System.Collections.Generic;
using System.Text;

namespace GameUI.Battle
{
    /// <summary>S7-7 技能 AI 状态测试：冷却/游标/缓放技能状态机（纯 C#）。</summary>
    public static class XBattleSkillAiTest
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

            // 1. 冷却：开始/递减/归零，互不影响
            var ai = new XBattleSkillAi();
            ai.StartCooldown(1, 3f);
            Check(ai.IsCoolingDown(1) && !ai.IsCoolingDown(0), "槽 1 冷却中，槽 0 就绪");
            Check(ai.CooldownTotal(1) == 3f && ai.CooldownRemaining(1) == 3f, "冷却总时长/剩余初值");
            ai.TickCooldowns(1.5f);
            Check(ai.CooldownRemaining(1) == 1.5f, "冷却按 delta 递减");
            ai.TickCooldowns(2f);
            Check(ai.CooldownRemaining(1) == 0f && !ai.IsCoolingDown(1), "冷却归零不变负");

            // 2. 冷却重置（换职业/开战）
            ai.StartCooldown(0, 5f);
            ai.ResetCooldowns();
            Check(ai.CooldownRemaining(0) == 0f && ai.CooldownTotal(0) == 0f && ai.Cursor == 0, "ResetCooldowns 清冷却与游标");

            // 3. 游标轮换：从当前游标起算 + 施放推进
            ai = new XBattleSkillAi();
            Check(ai.SlotFromCursor(0, 3) == 0 && ai.SlotFromCursor(2, 3) == 2, "游标 0 起始顺序");
            ai.MarkCast(1, 3);
            Check(ai.SlotFromCursor(0, 3) == 2 && ai.SlotFromCursor(1, 3) == 0, "施放后游标推进");
            ai.MarkCast(2, 6);
            Check(ai.Cursor == 3, "6 槽取模推进");
            Check(ai.SlotFromCursor(0, 0) == 0, "槽位数为 0 安全");

            // 4. Busy 缓放：登记/重试/成功
            ai = new XBattleSkillAi();
            ai.QueueBusy(2, 0f);
            Check(ai.HasQueued && ai.QueuedSlot == 2 && !ai.NeedApproach, "Busy 缓放登记");
            var casted = new List<int>();
            bool ok = ai.TickQueued(0.05f, false, true, slot => { casted.Add(slot); return false; });
            Check(!ok && casted.Count == 0, "首次重试延迟内不施放");
            ok = ai.TickQueued(0.11f, false, true, slot => { casted.Add(slot); return true; });
            Check(ok && casted.Count == 1 && casted[0] == 2, "到重试时刻补放成功");

            // 5. 施法中续期：不施放且推后截止
            ai = new XBattleSkillAi();
            ai.QueueBusy(1, 0f);
            Check(!ai.TickQueued(2.4f, true, true, slot => true), "施法中不补放");
            Check(ai.HasQueued, "施法中续期未过期");
            Check(!ai.TickQueued(4.0f, true, true, slot => true) && ai.HasQueued, "续期后 deadline 后移");

            // 6. 超时取消
            ai = new XBattleSkillAi();
            ai.QueueBusy(1, 0f);
            ai.TickQueued(3.0f, false, true, slot => false);
            Check(!ai.HasQueued, "超时自动取消");

            // 7. 战斗失效取消
            ai = new XBattleSkillAi();
            ai.QueueBusy(0, 0f);
            ai.TickQueued(0f, false, false, slot => true);
            Check(!ai.HasQueued, "战斗失效取消缓放");

            // 8. 失败重试间隔
            ai = new XBattleSkillAi();
            ai.QueueBusy(0, 0f);
            int attempts = 0;
            ai.TickQueued(0.2f, false, true, slot => { attempts++; return false; });
            ai.TickQueued(0.25f, false, true, slot => { attempts++; return false; });
            Check(attempts == 1, "失败后 0.2s 内不重试");
            ai.TickQueued(0.45f, false, true, slot => { attempts++; return false; });
            Check(attempts == 2, "重试间隔到再次尝试");

            // 9. 越界接近：Move → Stop
            ai = new XBattleSkillAi();
            ai.QueueOutOfRange(3, 2f, 0f);
            Check(ai.NeedApproach && ai.QueuedSlot == 3, "越界登记接近");
            Check(ai.TickApproach(0.5f, false, true, 5f) == XQueuedApproachStep.Move, "距离远 → 移动");
            Check(ai.TickApproach(0.6f, false, true, 1.5f) == XQueuedApproachStep.Stop, "进入射程 → 停止");
            Check(!ai.NeedApproach && ai.HasQueued, "停止后保留槽位等待补放");

            // 10. 接近取消：受击/超时/无目标
            ai = new XBattleSkillAi();
            ai.QueueOutOfRange(1, 2f, 0f);
            Check(ai.TickApproach(0.1f, true, true, 5f) == XQueuedApproachStep.Cancel && !ai.HasQueued, "受击取消接近");
            ai.QueueOutOfRange(1, 2f, 0f);
            Check(ai.TickApproach(2.5f, false, true, 5f) == XQueuedApproachStep.Cancel, "超时取消接近");
            ai.QueueOutOfRange(1, 2f, 0f);
            Check(ai.TickApproach(0.1f, false, false, 5f) == XQueuedApproachStep.Cancel, "无目标取消接近");

            // 11. 接近中补放被挂起
            ai = new XBattleSkillAi();
            ai.QueueOutOfRange(1, 2f, 0f);
            Check(!ai.TickQueued(0.5f, false, true, slot => true) && ai.HasQueued, "接近中不补放");

            string result = "[S7-7] 技能 AI 状态测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
