using System.Text;
using UnityEngine;

namespace NewFramework.UI
{
    /// <summary>
    /// S8 UI 安全区适配自测（纯锚点计算，不依赖运行时屏幕）。
    /// 调用：NewFramework.UI.UISafeAreaTest.RunAll()
    /// </summary>
    public static class UISafeAreaTest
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

        private static bool Near(float a, float b)
        {
            return Mathf.Abs(a - b) < 1e-4f;
        }

        public static string RunAll()
        {
            _pass = 0;
            _total = 0;
            Fails.Length = 0;

            Vector2 min;
            Vector2 max;

            // 1080x2400 屏，安全区底部让出 100px、顶部让出 100px
            UISafeArea.ComputeAnchors(new Rect(0f, 100f, 1080f, 2200f), 1080f, 2400f, out min, out max);
            Check(Near(min.x, 0f) && Near(min.y, 100f / 2400f), "安全区：下边界归一化");
            Check(Near(max.x, 1f) && Near(max.y, 2300f / 2400f), "安全区：上边界归一化");

            // 左右挖孔（刘海在左）
            UISafeArea.ComputeAnchors(new Rect(120f, 0f, 960f, 2400f), 1080f, 2400f, out min, out max);
            Check(Near(min.x, 120f / 1080f) && Near(max.x, 1080f / 1080f), "安全区：左右边界归一化");

            // 非法屏幕尺寸 → 全屏兜底
            UISafeArea.ComputeAnchors(new Rect(10f, 10f, 100f, 100f), 0f, 0f, out min, out max);
            Check(Near(min.x, 0f) && Near(min.y, 0f) && Near(max.x, 1f) && Near(max.y, 1f),
                  "安全区：非法尺寸退化为全屏");

            // 超出屏幕的安全区被钳制到 [0,1]
            UISafeArea.ComputeAnchors(new Rect(-50f, -50f, 2000f, 2600f), 1080f, 2400f, out min, out max);
            Check(Near(min.x, 0f) && Near(min.y, 0f) && Near(max.x, 1f) && Near(max.y, 1f),
                  "安全区：越界钳制");

            string result = "[S8] UI 安全区测试 PASS " + _pass + "/" + _total;
            if (_pass != _total) result += "\n" + Fails;
            return result;
        }
    }
}
