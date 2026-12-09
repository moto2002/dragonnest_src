using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// Tween 组（P9-3.4，对应原版 NGUI UITweener + TweenGroup 的语义等价实现）。
    ///
    /// 由若干 <see cref="TweenItem"/> 组成，支持并行（Parallel，全部同时起跑）/ 依次（Sequential，前一条完成再下一条）播放。
    /// 属性覆盖：Move（anchoredPosition）/ Scale（等比 localScale）/ Alpha（Graphic 颜色透明度）/ Fill（Image.fillAmount）。
    ///
    /// 使用：
    ///   var tg = go.AddComponent&lt;TweenGroup&gt;();
    ///   tg.items = new[] { new TweenGroup.TweenItem { target = rt.gameObject, prop = TweenGroup.Prop.Move,
    ///                      from = new Vector2(0, 0), to = new Vector2(0, 200), duration = 0.5f } };
    ///   tg.mode = TweenGroup.Mode.Sequential;
    ///   tg.onFinished = () => ...;
    ///   tg.Play();
    ///
    /// 播放完成打日志 [TweenGroup] 播放完成，供 Play 验收断言。
    /// </summary>
    public class TweenGroup : MonoBehaviour
    {
        /// <summary>缓动属性类型。</summary>
        public enum Prop
        {
            Move,       // anchoredPosition from→to
            Scale,      // localScale 等比 from.x→to.x
            Alpha,      // Graphic 颜色 alpha from.x→to.x
            Fill        // Image.fillAmount from.x→to.x
        }

        /// <summary>缓动曲线。</summary>
        public enum Ease { Linear, OutQuad, InQuad }

        /// <summary>播放方式。</summary>
        public enum Mode { Parallel, Sequential }

        /// <summary>单条 Tween。from/to 在 Move 下用 x,y，其余属性取 x 分量。</summary>
        [Serializable]
        public class TweenItem
        {
            public GameObject target;
            public Prop prop = Prop.Move;
            public Vector2 from = Vector2.zero;
            public Vector2 to = Vector2.one;
            public float duration = 0.3f;
            public Ease ease = Ease.OutQuad;
        }

        public Mode mode = Mode.Parallel;
        public TweenItem[] items = Array.Empty<TweenItem>();

        /// <summary>整组播放完成回调（C# 直接绑定；Lua 经 Lua_TweenBind 绑全局函数）。</summary>
        public event Action onFinished;

        public bool Playing { get; private set; }

        private Coroutine _run;

        /// <summary>开始播放（正在播放时先停再播）。</summary>
        public void Play()
        {
            Stop();
            if (items == null || items.Length == 0)
            {
                XDebug.singleton.AddWarningLog("[TweenGroup] 无 Tween 条目，跳过: ", name);
                return;
            }
            Playing = true;
            _run = StartCoroutine(RunAll());
        }

        /// <summary>停止播放（停在当前状态，不回调 onFinished）。</summary>
        public void Stop()
        {
            if (_run != null)
            {
                StopCoroutine(_run);
                _run = null;
            }
            Playing = false;
        }

        private IEnumerator RunAll()
        {
            if (mode == Mode.Parallel)
            {
                for (int i = 0; i < items.Length; i++)
                    StartCoroutine(RunOne(items[i]));
                yield return new WaitForSeconds(MaxDuration());
            }
            else
            {
                for (int i = 0; i < items.Length; i++)
                {
                    yield return RunOne(items[i]);
                }
            }

            Playing = false;
            _run = null;
            XDebug.singleton.AddLog("[TweenGroup] 播放完成: ", name,
                " items=", items.Length.ToString(), " mode=", mode.ToString());
            if (onFinished != null) onFinished();
        }

        private float MaxDuration()
        {
            float max = 0f;
            for (int i = 0; i < items.Length; i++)
                max = Mathf.Max(max, Mathf.Max(0.0001f, items[i].duration));
            return max;
        }

        private IEnumerator RunOne(TweenItem item)
        {
            if (item == null || item.target == null)
            {
                XDebug.singleton.AddWarningLog("[TweenGroup] Tween 条目缺 target，跳过");
                yield break;
            }

            float dur = Mathf.Max(0.0001f, item.duration);
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                Apply(item, EaseK(k, item.ease));
                yield return null;
            }
            Apply(item, 1f);
        }

        private static float EaseK(float k, Ease ease)
        {
            switch (ease)
            {
                case Ease.Linear: return k;
                case Ease.InQuad: return k * k;
                case Ease.OutQuad: return 1f - (1f - k) * (1f - k);
                default: return k;
            }
        }

        private static void Apply(TweenItem item, float k)
        {
            GameObject go = item.target;
            if (go == null) return;

            switch (item.prop)
            {
                case Prop.Move:
                    RectTransform rt = go.transform as RectTransform;
                    if (rt != null) rt.anchoredPosition = Vector2.LerpUnclamped(item.from, item.to, k);
                    break;

                case Prop.Scale:
                    float s = Mathf.LerpUnclamped(item.from.x, item.to.x, k);
                    go.transform.localScale = new Vector3(s, s, 1f);
                    break;

                case Prop.Alpha:
                    Graphic g = go.GetComponent<Graphic>();
                    if (g != null)
                    {
                        Color c = g.color;
                        c.a = Mathf.LerpUnclamped(item.from.x, item.to.x, k);
                        g.color = c;
                    }
                    break;

                case Prop.Fill:
                    Image img = go.GetComponent<Image>();
                    if (img != null) img.fillAmount = Mathf.LerpUnclamped(item.from.x, item.to.x, k);
                    break;
            }
        }
    }
}
