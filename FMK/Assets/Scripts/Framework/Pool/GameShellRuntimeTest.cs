using System;
using UnityEngine;
using NewFramework.Update;
using NewFramework.Version;

namespace NewFramework.Update
{
    /// <summary>
    /// P10-G2：XShell 运行特性自测（TimeMagic 慢放/恢复 + Reboot 标志，对齐原版 src/XUpdater/XShell.cs）。
    /// 调用：NewFramework.Pool.GameShellRuntimeTest.RunAll()
    /// 注意：直接读写 Time.timeScale 全局态——用 try/finally 恢复 1f，避免污染其它测试。
    /// </summary>
    public static class GameShellRuntimeTest
    {
        private static int _pass;
        private static int _total;
        private static readonly System.Text.StringBuilder Fails = new System.Text.StringBuilder();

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

            float saved = Time.timeScale;
            // 编辑态 XUpdater.IsDone=false 会拦住 Pause/PostUpdate（游戏期守卫）——
            // 反射置 _updateDone=true 模拟游戏期（对应 Play 真实状态），finally 恢复。
            var doneField = typeof(XUpdater).GetField("_updateDone",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            bool savedDone = (bool)doneField.GetValue(XUpdater.singleton);
            doneField.SetValue(XUpdater.singleton, true);
            try
            {
                TestTimeMagicSet();
                TestTimeMagicRejectWhileSlow();
                TestTimeMagicBack();
                TestPauseCheckerRestoreToMagic();
                TestRebootFlagOnce();
            }
            finally
            {
                Time.timeScale = saved;
                doneField.SetValue(XUpdater.singleton, savedDone);
            }

            string result = "[P10-G2] 运行特性测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        private static GameShell NewShell()
        {
            return new GameShell();
        }

        private static void TestTimeMagicSet()
        {
            Time.timeScale = 1f; // 各测试间状态隔离
            GameShell shell = NewShell();
            float r = shell.TimeMagic(0.5f);
            Check(Time.timeScale == 0.5f, "TimeMagic 设 0.5 生效");
            Check(r == 0.5f, "TimeMagic 返回当前 timeScale");
        }

        private static void TestTimeMagicRejectWhileSlow()
        {
            Time.timeScale = 1f;
            GameShell shell = NewShell();
            shell.TimeMagic(0.5f);
            float r = shell.TimeMagic(0.2f);
            Check(r == 0.5f, "已慢放中二次 TimeMagic 被拒（原版语义）");
            shell.TimeMagicBack();
        }

        private static void TestTimeMagicBack()
        {
            Time.timeScale = 1f;
            GameShell shell = NewShell();
            shell.TimeMagic(0.5f);
            shell.TimeMagicBack();
            Check(Time.timeScale == 1f, "TimeMagicBack 恢复原速");
        }

        private static void TestPauseCheckerRestoreToMagic()
        {
            Time.timeScale = 1f;
            GameShell shell = NewShell();
            shell.TimeMagic(0.5f);
            shell.Pause = true;
            // Pause 是触发器语义，Update 游戏期应用；直接经 timeScale 校验语义：恢复后应回 0.5 而非 1。
            // 这里通过反射调私有 PauseChecker 模拟一帧应用。
            var m = typeof(GameShell).GetMethod("PauseChecker",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            m.Invoke(shell, null);
            Check(Time.timeScale == 0f, "暂停应用 timeScale=0");
            shell.Pause = false;
            m.Invoke(shell, null);
            Check(Time.timeScale == 0.5f, "解除暂停恢复到 TimeMagic 慢放值（非 1）");
            shell.TimeMagicBack();
        }

        private static void TestRebootFlagOnce()
        {
            GameShell shell = NewShell();
            int fired = 0;
            shell.OnReboot += () => fired++;
            shell.RequestReboot();
            Check(shell.RebootRequested, "Reboot 置位");
            shell.PostUpdate();
            Check(fired == 1, "PostUpdate 触发 OnReboot 一次");
            Check(!shell.RebootRequested, "触发后标志自动清除");
            shell.PostUpdate();
            Check(fired == 1, "标志清除后不再触发");
        }
    }
}
