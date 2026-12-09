using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// 富文本标签（原版 UILabelSymbol 语义的 UGUI 等价实现，P9-3.2）。
    ///
    /// 继承 UGUI Text，在普通文本之上支持三种标记：
    ///   1. {var}       —— 变量替换：SetVariable(key, value) 后 SetRichText 时替换；
    ///   2. [icon=xxx]  —— 内联图标：解析为一个空格占位（不破版式），渲染后按字符
    ///                     包围盒把 Sprite Image 叠放在占位处；
    ///   3. [url=xxx]text[/url] —— 超链接：显示 text，点击命中区间后回调
    ///                     LinkClicked(url)，参数为 url 本身。
    ///
    /// 与 UGUI Text / TMP 混排：本组件就是 Text，天然同行/同布局排版；
    /// 标记替换不改变字符宽度语义（icon 占一个空格宽），换行、对齐由 Text 自己保证。
    ///
    /// 使用：
    ///   var rt = go.AddComponent&lt;RichText&gt;();
    ///   rt.SetIcon("gold", sprite);
    ///   rt.SetVariable("player", "勇士");
    ///   rt.SetRichText("你好{player} [icon=gold] [url=dn://shop]商店[/url]");
    ///   rt.LinkClicked += url => Debug.Log(url);
    /// </summary>
    public class RichText : Text, IPointerClickHandler
    {
        /// <summary>超链接点击回调，参数为标记中的 url。</summary>
        public event Action<string> LinkClicked;

        /// <summary>图标来源：未注册的名字渲染为空占位并 warning。</summary>
        private readonly Dictionary<string, Sprite> _icons = new Dictionary<string, Sprite>();

        private readonly Dictionary<string, string> _variables = new Dictionary<string, string>();
        private readonly List<Hyperlink> _links = new List<Hyperlink>();
        private readonly List<IconSlot> _iconSlots = new List<IconSlot>();
        private readonly List<Image> _iconImages = new List<Image>();
        private string _raw = string.Empty;
        private string _lastLayoutKey = null;

        private static readonly Regex TagRegex = new Regex(
            @"\[icon=(?<icon>[^\]]+)\]|\[url=(?<url>[^\]]+)\](?<text>.*?)\[/url\]",
            RegexOptions.Compiled | RegexOptions.Singleline);

        /// <summary>解析后的纯文本（变量已替换、标记已展开），即 Text 实际显示内容。</summary>
        public string ParsedText { get; private set; } = string.Empty;

        /// <summary>当前解析出的超链接数量。</summary>
        public int LinkCount => _links.Count;

        /// <summary>当前解析出的图标占位数量。</summary>
        public int IconCount => _iconSlots.Count;

        // ============================================================
        //  对外 API
        // ============================================================

        /// <summary>设置原始文本（含标记），立即解析并刷新显示。</summary>
        public void SetRichText(string raw)
        {
            _raw = raw ?? string.Empty;
            Parse(_raw);
            text = ParsedText;
            _lastLayoutKey = null; // 强制重排图标
        }

        /// <summary>设置变量并按当前原始文本重新解析。</summary>
        public void SetVariable(string key, string value)
        {
            _variables[key] = value;
            SetRichText(_raw);
        }

        /// <summary>注册图标 Sprite 并刷新图标层。</summary>
        public void SetIcon(string name, Sprite sprite)
        {
            _icons[name] = sprite;
            _lastLayoutKey = null;
        }

        /// <summary>
        /// 命中测试：返回局部坐标点所在字符索引对应的超链接 url（不在任何链接上返回 null）。
        /// localPoint 为相对本 RectTransform 的局部坐标（与 ScreenPointToLocalPointInRectangle 输出同空间）。
        /// </summary>
        public string GetLinkAtPosition(Vector2 localPoint)
        {
            int charIndex = GetCharIndexAtLocalPoint(localPoint);
            if (charIndex < 0) return null;
            for (int i = 0; i < _links.Count; i++)
            {
                if (charIndex >= _links[i].start && charIndex < _links[i].end) return _links[i].url;
            }
            return null;
        }

        /// <summary>取第 i 个超链接的 url（测试/调试用）。</summary>
        public string GetLinkUrl(int i) => (i >= 0 && i < _links.Count) ? _links[i].url : null;

        public void OnPointerClick(PointerEventData eventData)
        {
            Vector2 local;
            Camera cam = eventData.pressEventCamera ?? eventData.enterEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position, cam, out local))
                return;
            string url = GetLinkAtPosition(local);
            if (url == null) return;
            XDebug.singleton.AddLog("[RichText] 超链接点击: ", url);
            if (LinkClicked != null) LinkClicked(url);
        }

        // ============================================================
        //  解析
        // ============================================================

        private void Parse(string raw)
        {
            string expanded = ExpandVariables(raw);
            var sb = new StringBuilder(expanded.Length);
            _links.Clear();
            _iconSlots.Clear();

            int cursor = 0; // 上个匹配结束位置
            foreach (Match m in TagRegex.Matches(expanded))
            {
                // 拷贝匹配起点之前的普通文本，标记区间以输出长度为准
                sb.Append(expanded, cursor, m.Index - cursor);
                cursor = m.Index + m.Length;

                if (m.Groups["icon"].Success)
                {
                    string iconName = m.Groups["icon"].Value;
                    _iconSlots.Add(new IconSlot { name = iconName, charIndex = sb.Length });
                    sb.Append(' '); // 空格占位，保证宽度不破版
                }
                else
                {
                    string url = m.Groups["url"].Value;
                    string linkText = m.Groups["text"].Value;
                    _links.Add(new Hyperlink { url = url, start = sb.Length, end = sb.Length + linkText.Length });
                    sb.Append(linkText);
                }
            }
            if (cursor < expanded.Length) sb.Append(expanded, cursor, expanded.Length - cursor);

            ParsedText = sb.ToString();
        }

        private string ExpandVariables(string raw)
        {
            if (_variables.Count == 0 || string.IsNullOrEmpty(raw)) return raw;
            string s = raw;
            foreach (var kv in _variables) s = s.Replace("{" + kv.Key + "}", kv.Value);
            return s;
        }

        // ============================================================
        //  图标布局（占位空格 → 叠放 Sprite）
        // ============================================================

        private void LateUpdate()
        {
            SyncIconLayout();
        }

        private void SyncIconLayout()
        {
            Rect rect = rectTransform.rect;
            string key = text + "|" + rect.width + "x" + rect.height + "|" + fontSize + "|" + _iconSlots.Count;
            if (key == _lastLayoutKey) return;

            bool allResolved = true;

            while (_iconImages.Count < _iconSlots.Count)
            {
                var imgGo = new GameObject("[RichIcon]", typeof(RectTransform), typeof(Image));
                imgGo.transform.SetParent(rectTransform, false);
                imgGo.GetComponent<Image>().raycastTarget = false;
                _iconImages.Add(imgGo.GetComponent<Image>());
            }
            for (int i = 0; i < _iconImages.Count; i++) _iconImages[i].gameObject.SetActive(i < _iconSlots.Count);

            for (int i = 0; i < _iconSlots.Count; i++)
            {
                IconSlot slot = _iconSlots[i];
                Rect charRect = GetIconRect(slot.charIndex);
                Image img = _iconImages[i];
                if (charRect.width < 0f) // 找不到参考字形（尚未生成顶点等），本帧不缓存，下一帧重试
                {
                    img.gameObject.SetActive(false);
                    allResolved = false;
                    continue;
                }

                Sprite sp;
                if (!_icons.TryGetValue(slot.name, out sp) || sp == null)
                {
                    XDebug.singleton.AddWarningLog("[RichText] 未注册图标: ", slot.name);
                    img.gameObject.SetActive(false);
                    continue;
                }

                // 图标占住空格位置：尺寸 = 字号见方，落笔位置起排，垂直居中于参考字形
                img.sprite = sp;
                img.preserveAspect = true;
                RectTransform imgRt = img.rectTransform;
                imgRt.anchorMin = new Vector2(0f, 0f);
                imgRt.anchorMax = new Vector2(0f, 0f);
                imgRt.pivot = new Vector2(0.5f, 0.5f);
                imgRt.sizeDelta = new Vector2(charRect.width, charRect.height);
                // 文本生成空间原点 = 文本区左下角，映射回 pivot 局部空间
                imgRt.anchoredPosition = new Vector2(
                    charRect.center.x + rect.xMin,
                    charRect.center.y + rect.yMin);
            }

            if (allResolved) _lastLayoutKey = key; // 全部落位才缓存，否则下帧重试
        }

        // ============================================================
        //  字符包围盒 / 命中测试
        // ============================================================

        /// <summary>
        /// 取第 glyphIndex 个字形 quad 的包围盒（文本生成空间，左下角原点）。
        /// TextGenerator 会跳过空白字符的 quad（顶点数 = 非空白字符数 × 4），
        /// 因此字符串索引必须先经 MapCharToGlyphIndex 映射；越界返回 width=-1。
        /// </summary>
        private Rect GetGlyphRect(int glyphIndex)
        {
            IList<UIVertex> verts = cachedTextGenerator.verts;
            int vi = glyphIndex * 4;
            if (glyphIndex < 0 || vi + 3 >= verts.Count) return new Rect(0f, 0f, -1f, -1f);
            Vector2 min = verts[vi].position;
            Vector2 max = min;
            for (int k = 1; k < 4; k++)
            {
                Vector2 p = verts[vi + k].position;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>字符串字符索引 → 字形顶点索引（跳过空白字符）；无效返回 -1。</summary>
        private int MapCharToGlyphIndex(int charIndex)
        {
            string s = text;
            if (charIndex < 0 || charIndex >= s.Length) return -1;
            int glyph = 0;
            for (int i = 0; i < charIndex; i++)
                if (!char.IsWhiteSpace(s[i])) glyph++;
            if (char.IsWhiteSpace(s[charIndex])) return -1; // 空白字符本身没有 quad
            return glyph;
        }

        /// <summary>
        /// 图标占位（空格字符）的显示矩形：用紧邻的前一个字形确定落笔 x（其 xMax）与行高 y，
        /// 尺寸 = 字号见方；若占位在行首则用后一个字形的 xMin 左界。无效返回 width=-1。
        /// </summary>
        private Rect GetIconRect(int charIndex)
        {
            string s = text;
            // 向前找最近的有字形字符
            for (int i = charIndex - 1; i >= 0; i--)
            {
                int g = MapCharToGlyphIndex(i);
                if (g < 0) continue;
                Rect gRect = GetGlyphRect(g);
                if (gRect.width < 0f) return gRect; // 顶点尚未生成
                float side = fontSize;
                return new Rect(gRect.xMax, gRect.center.y - side * 0.5f, side, side);
            }
            // 占位在开头：向后找
            for (int i = charIndex + 1; i < s.Length; i++)
            {
                int g = MapCharToGlyphIndex(i);
                if (g < 0) continue;
                Rect gRect = GetGlyphRect(g);
                if (gRect.width < 0f) return gRect;
                float side = fontSize;
                return new Rect(gRect.xMin - side, gRect.center.y - side * 0.5f, side, side);
            }
            return new Rect(0f, 0f, -1f, -1f);
        }

        /// <summary>局部坐标 → 字符索引（命中该字形 quad 即返回其字符）；未命中返回 -1。</summary>
        private int GetCharIndexAtLocalPoint(Vector2 localPoint)
        {
            Rect rect = rectTransform.rect;
            // 文本生成空间原点 = 文本区左下角
            Vector2 p = localPoint - new Vector2(rect.xMin, rect.yMin);

            var gen = cachedTextGenerator;
            string s = text;
            for (int g = 0; g < gen.verts.Count / 4; g++)
            {
                Rect cr = GetGlyphRect(g);
                if (cr.width <= 0f) continue;
                if (p.x >= cr.xMin - 2f && p.x <= cr.xMax + 2f && p.y >= cr.yMin - 2f && p.y <= cr.yMax + 2f)
                {
                    // 反查：第 g 个字形对应哪个字符
                    int seen = 0;
                    for (int i = 0; i < s.Length; i++)
                    {
                        if (!char.IsWhiteSpace(s[i]))
                        {
                            if (seen == g) return i;
                            seen++;
                        }
                    }
                }
            }
            return -1;
        }

        private struct Hyperlink
        {
            public string url;
            public int start; // 显示文本中的起始可见字符索引（含）
            public int end;   // 结束索引（不含）
        }

        private struct IconSlot
        {
            public string name;
            public int charIndex; // 占位空格的可见字符索引
        }
    }
}
