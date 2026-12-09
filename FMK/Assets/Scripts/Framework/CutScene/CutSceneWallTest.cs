using System.Text;
using UnityEngine;

namespace NewFramework.CutScene
{
    /// <summary>
    /// P10-G3：过场阻挡墙触发逻辑自测（纯 C#，对齐原版 XWall/XCutsceneWall 语义）。
    /// 调用：NewFramework.CutScene.CutSceneWallTest.RunAll()
    /// </summary>
    public static class CutSceneWallTest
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

            TestForwardCrossing();
            TestBackwardCrossing();
            TestNoCrossing();
            TestOnceOnly();
            TestNoMove();
            TestReset();

            string result = "[P10-G3] 过场阻挡墙测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }

        /// <summary>墙面：x 从 -2 到 2，位于 z=5，朝向 +z。</summary>
        private static CutSceneWall NewWall()
        {
            return new CutSceneWall
            {
                CutScene = "test_cutscene",
                Left = new Vector3(-2f, 0f, 5f),
                Right = new Vector3(2f, 0f, 5f),
                Forward = Vector3.forward,
            };
        }

        private static void TestForwardCrossing()
        {
            var wall = NewWall();
            bool hit = wall.CheckCrossing(new Vector3(0f, 0f, 4f), new Vector3(0f, 0f, 6f), out bool forward);
            Check(hit, "顺墙朝向穿越命中");
            Check(forward, "顺墙朝向 forward=true");
            Check(wall.Played, "命中后标记已触发");
        }

        private static void TestBackwardCrossing()
        {
            var wall = NewWall();
            bool hit = wall.CheckCrossing(new Vector3(0f, 0f, 6f), new Vector3(0f, 0f, 4f), out bool forward);
            Check(hit, "逆墙朝向穿越命中");
            Check(!forward, "逆墙朝向 forward=false");
        }

        private static void TestNoCrossing()
        {
            var wall = NewWall();
            Check(!wall.CheckCrossing(new Vector3(0f, 0f, 4f), new Vector3(3f, 0f, 4f), out _),
                "平行移动不命中");
            Check(!wall.CheckCrossing(new Vector3(5f, 0f, 4f), new Vector3(5f, 0f, 6f), out _),
                "墙外穿越不命中");
            Check(!wall.Played, "未命中不标记");
        }

        private static void TestOnceOnly()
        {
            var wall = NewWall();
            Check(wall.CheckCrossing(new Vector3(0f, 0f, 4f), new Vector3(0f, 0f, 6f), out _), "首次穿越命中");
            Check(!wall.CheckCrossing(new Vector3(0f, 0f, 4f), new Vector3(0f, 0f, 6f), out _),
                "已触发后再次穿越不重复触发（只播一次）");
        }

        private static void TestNoMove()
        {
            var wall = NewWall();
            Check(!wall.CheckCrossing(new Vector3(0f, 0f, 5f), new Vector3(0f, 0f, 5f), out _),
                "零位移不检测（原版 sqrMagnitude>0 守卫）");
        }

        private static void TestReset()
        {
            var wall = NewWall();
            wall.CheckCrossing(new Vector3(0f, 0f, 4f), new Vector3(0f, 0f, 6f), out _);
            wall.Reset();
            Check(!wall.Played, "Reset 清触发标记");
            Check(wall.CheckCrossing(new Vector3(0f, 0f, 4f), new Vector3(0f, 0f, 6f), out _),
                "Reset 后可再次触发");
        }
    }
}
