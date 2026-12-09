using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// 常用控件集（P9-3.4）：CheckBox / ComboBox / Slider / Progress / TextList。
    ///
    /// 共同约定（对应原版 NGUI UICheckbox / UIComboBox / UISlider / UIProgressBar / UIInput 系）：
    ///   - 全部 UGUI 动态构建（Awake 内自建底图/文字，不需要 Prefab），风格与 ModalDlg 一致；
    ///   - 统一事件回调 <c>onValueChanged</c>（Action 泛型签名），C# 直接 += 绑定，
    ///     Lua 经 <see cref="NewFramework.Lua.LuaExtBridge"/> 的 Lua_Ctl* 系列绑定全局函数；
    ///   - 程序赋值走 Set* (value, invoke)，invoke=false 时不触发回调（初始化场景）。
    /// </summary>
    public static class UIControlsDoc { }

    // ============================================================
    //  UICheckBox：勾选框（点击整块区域切换）
    // ============================================================

    /// <summary>勾选框。回调签名 Action&lt;bool&gt;（当前勾选状态）。</summary>
    public class UICheckBox : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>勾选状态变化回调（点击切换 / SetIsOn(invoke=true) 时触发）。</summary>
        public event Action<bool> onValueChanged;

        public bool IsOn { get; private set; }

        private Image _bg;
        private Image _check;
        private Text _label;
        private bool _built;

        /// <summary>设置勾选状态。invoke=false 时不触发回调（用于初始化/程序同步）。</summary>
        public void SetIsOn(bool on, bool invoke = true)
        {
            IsOn = on;
            EnsureBuilt();
            if (_check != null) _check.gameObject.SetActive(on);
            if (invoke && onValueChanged != null) onValueChanged(on);
        }

        /// <summary>设置右侧文字。</summary>
        public void SetLabel(string text)
        {
            EnsureBuilt();
            if (_label != null) _label.text = text ?? string.Empty;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            SetIsOn(!IsOn);
        }

        private void Awake() { EnsureBuilt(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            _bg = UiUtil.ImageChild(transform, "Bg", new Color(1f, 1f, 1f, 0.18f), Vector2.zero, new Vector2(36, 36));

            RectTransform checkRt = UiUtil.Child(transform, "Check");
            checkRt.anchoredPosition = Vector2.zero;
            checkRt.sizeDelta = new Vector2(24, 24);
            _check = checkRt.gameObject.AddComponent<Image>();
            _check.color = new Color(0.3f, 0.85f, 0.4f, 1f);
            _check.raycastTarget = false;

            _label = UiUtil.LabelChild(transform, "Label", "选项", 24, Color.white,
                new Vector2(140, 0), new Vector2(240, 40), TextAnchor.MiddleLeft);

            SetIsOn(IsOn, false);
        }
    }

    // ============================================================
    //  UIComboBox：下拉框（点击头部展开选项列表，点击选项收起并回调）
    // ============================================================

    /// <summary>下拉框。回调签名 Action&lt;int, string&gt;（选项索引 / 文本）。</summary>
    public class UIComboBox : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>选项变化回调（SelectIndex(invoke=true) / 点击选项时触发）。</summary>
        public event Action<int, string> onValueChanged;

        public int SelectedIndex { get; private set; } = -1;

        private readonly List<string> _options = new List<string>();
        private Text _valueText;
        private RectTransform _dropdown;
        private bool _built;

        /// <summary>当前选中项文本（未选中返回空串）。</summary>
        public string SelectedText
        {
            get
            {
                return SelectedIndex >= 0 && SelectedIndex < _options.Count ? _options[SelectedIndex] : string.Empty;
            }
        }

        public int OptionCount => _options.Count;

        /// <summary>追加选项。首个选项自动选中（不触发回调）。</summary>
        public void AddOption(string label)
        {
            _options.Add(label ?? string.Empty);
            EnsureBuilt();
            if (SelectedIndex < 0) SelectIndex(_options.Count - 1, false);
        }

        /// <summary>按索引选中。invoke=false 时不触发回调。</summary>
        public void SelectIndex(int index, bool invoke = true)
        {
            if (index < 0 || index >= _options.Count)
            {
                XDebug.singleton.AddWarningLog("[UIComboBox] 选项索引越界: ", index.ToString(),
                    "/", _options.Count.ToString());
                return;
            }

            SelectedIndex = index;
            EnsureBuilt();
            if (_valueText != null) _valueText.text = _options[index];
            Close();

            if (invoke && onValueChanged != null) onValueChanged(index, _options[index]);
        }

        /// <summary>收起下拉列表。</summary>
        public void Close()
        {
            if (_dropdown != null) _dropdown.gameObject.SetActive(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            EnsureBuilt();
            if (_dropdown.gameObject.activeSelf)
            {
                Close();
                return;
            }

            // 重建选项行（选项少，直接重建最简单）
            float rowH = 44f;
            _dropdown.sizeDelta = new Vector2(sizeDelta.x, _options.Count * rowH);
            for (int i = _dropdown.childCount - 1; i >= 0; i--)
                Destroy(_dropdown.GetChild(i).gameObject);

            for (int i = 0; i < _options.Count; i++)
            {
                int index = i;   // 闭包捕获
                Button row = UiUtil.ButtonChild(_dropdown, "Opt" + i.ToString(), _options[i], 22,
                    new Vector2(0, -(i + 0.5f) * rowH), new Vector2(_dropdown.sizeDelta.x - 8, rowH - 6));
                row.onClick.AddListener(delegate { SelectIndex(index); });
            }
            _dropdown.gameObject.SetActive(true);
        }

        private Vector2 sizeDelta
        {
            get
            {
                RectTransform rt = transform as RectTransform;
                return rt != null ? rt.sizeDelta : new Vector2(240, 48);
            }
        }

        private void Awake() { EnsureBuilt(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            UiUtil.ImageChild(transform, "Bg", new Color(1f, 1f, 1f, 0.15f), Vector2.zero, sizeDelta);
            _valueText = UiUtil.LabelChild(transform, "Value", "-", 22, Color.white,
                new Vector2(-20, 0), new Vector2(sizeDelta.x - 80, 40), TextAnchor.MiddleLeft);
            _valueText.rectTransform.offsetMin = new Vector2(16, 0);
            UiUtil.LabelChild(transform, "Arrow", "▼", 20, new Color(1f, 1f, 1f, 0.7f),
                new Vector2(sizeDelta.x * 0.5f - 28f, 0), new Vector2(40, 40), TextAnchor.MiddleCenter);

            RectTransform dropRt = UiUtil.Child(transform, "Dropdown");
            dropRt.anchorMin = new Vector2(0f, 1f);
            dropRt.anchorMax = new Vector2(0f, 1f);
            dropRt.pivot = new Vector2(0f, 1f);
            dropRt.anchoredPosition = new Vector2(0, -6);
            dropRt.sizeDelta = new Vector2(sizeDelta.x, 0);
            var dropBg = dropRt.gameObject.AddComponent<Image>();
            dropBg.color = new Color(0.1f, 0.12f, 0.18f, 0.98f);
            _dropdown = dropRt;
            _dropdown.gameObject.SetActive(false);
        }
    }

    // ============================================================
    //  UISlider：滑块（拖动把手改值）
    // ============================================================

    /// <summary>滑块。值域 0..1，回调签名 Action&lt;float&gt;。</summary>
    public class UISlider : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        /// <summary>值变化回调（拖动 / SetValue(invoke=true) 时触发）。</summary>
        public event Action<float> onValueChanged;

        public float Value { get; private set; }

        private RectTransform _track;
        private Image _fill;
        private RectTransform _handle;
        private bool _built;

        /// <summary>设置值（0..1 自动截断）。invoke=false 时不触发回调。</summary>
        public void SetValue(float value, bool invoke = true)
        {
            Value = Mathf.Clamp01(value);
            EnsureBuilt();
            if (_fill != null) _fill.fillAmount = Value;
            if (_track != null && _handle != null)
            {
                float w = _track.rect.width;
                _handle.anchoredPosition = new Vector2(-w * 0.5f + Value * w, 0);
            }
            if (invoke && onValueChanged != null) onValueChanged(Value);
        }

        public void OnBeginDrag(PointerEventData eventData) { OnDrag(eventData); }

        public void OnDrag(PointerEventData eventData)
        {
            EnsureBuilt();
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _track, eventData.position, eventData.pressEventCamera, out local))
                return;

            float w = _track.rect.width;
            if (w <= 1f) return;
            SetValue((local.x + w * 0.5f) / w);
        }

        private void Awake() { EnsureBuilt(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            RectTransform rt = transform as RectTransform;
            Vector2 size = rt != null ? rt.sizeDelta : new Vector2(280, 40);

            _track = UiUtil.ImageChild(transform, "Track", new Color(1f, 1f, 1f, 0.15f),
                Vector2.zero, size).rectTransform;

            RectTransform fillRt = UiUtil.Child(_track, "Fill");
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2, 2);
            fillRt.offsetMax = new Vector2(-2, -2);
            _fill = fillRt.gameObject.AddComponent<Image>();
            _fill.color = new Color(0.3f, 0.8f, 1f, 1f);
            _fill.type = Image.Type.Filled;
            _fill.fillMethod = Image.FillMethod.Horizontal;
            _fill.fillAmount = 0f;
            _fill.raycastTarget = false;

            RectTransform handleRt = UiUtil.Child(_track, "Handle");
            handleRt.sizeDelta = new Vector2(26, 26);
            _handle = handleRt;
            var handleImg = handleRt.gameObject.AddComponent<Image>();
            handleImg.color = new Color(0.95f, 0.95f, 1f, 1f);
        }
    }

    // ============================================================
    //  UIProgress：进度条（程序驱动，SetProgress 触发回调）
    // ============================================================

    /// <summary>进度条。值域 0..1，回调签名 Action&lt;float&gt;（SetProgress(invoke=true) 时触发）。</summary>
    public class UIProgress : MonoBehaviour
    {
        /// <summary>进度变化回调。</summary>
        public event Action<float> onValueChanged;

        public float Value { get; private set; }

        private Image _fill;
        private Text _pct;
        private bool _built;

        /// <summary>设置进度（0..1 自动截断）。invoke=false 时不触发回调。</summary>
        public void SetProgress(float value, bool invoke = true)
        {
            Value = Mathf.Clamp01(value);
            EnsureBuilt();
            if (_fill != null) _fill.fillAmount = Value;
            if (_pct != null) _pct.text = Mathf.RoundToInt(Value * 100f).ToString() + "%";
            if (invoke && onValueChanged != null) onValueChanged(Value);
        }

        private void Awake() { EnsureBuilt(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            RectTransform rt = transform as RectTransform;
            Vector2 size = rt != null ? rt.sizeDelta : new Vector2(300, 32);

            UiUtil.ImageChild(transform, "Track", new Color(1f, 1f, 1f, 0.15f), Vector2.zero, size);

            RectTransform fillRt = UiUtil.Child(transform, "Fill");
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2, 2);
            fillRt.offsetMax = new Vector2(-2, -2);
            _fill = fillRt.gameObject.AddComponent<Image>();
            _fill.color = new Color(0.3f, 0.85f, 0.45f, 1f);
            _fill.type = Image.Type.Filled;
            _fill.fillMethod = Image.FillMethod.Horizontal;
            _fill.fillAmount = 0f;
            _fill.raycastTarget = false;

            _pct = UiUtil.LabelChild(transform, "Pct", "0%", 20, Color.white, Vector2.zero, size, TextAnchor.MiddleCenter);
        }
    }

    // ============================================================
    //  UITextList：滚动文本列表（聊天/日志窗，逐行追加）
    // ============================================================

    /// <summary>滚动文本列表。回调签名 Action&lt;string&gt;（追加的一行文本）。</summary>
    public class UITextList : MonoBehaviour
    {
        /// <summary>追加一行后的回调。</summary>
        public event Action<string> onLineAppended;

        public int LineCount { get; private set; }

        private Text _content;
        private RectTransform _contentRt;
        private ScrollRect _scroll;
        private bool _built;

        /// <summary>追加一行（自动滚动到底部），并触发回调。</summary>
        public void AppendLine(string line)
        {
            EnsureBuilt();
            _content.text = (LineCount > 0 ? _content.text + "\n" : string.Empty) + (line ?? string.Empty);
            LineCount++;

            // 顶部锚定 + 顶部轴心：贴底 = 偏移归零
            if (_contentRt != null) _contentRt.anchoredPosition = new Vector2(0, 0);
            if (_scroll != null) _scroll.verticalNormalizedPosition = LineCount > 0 ? 0f : 1f;

            if (onLineAppended != null) onLineAppended(line);
        }

        /// <summary>清空全部行（不触发回调）。</summary>
        public void Clear()
        {
            EnsureBuilt();
            _content.text = string.Empty;
            LineCount = 0;
        }

        private void Awake() { EnsureBuilt(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            _built = true;

            RectTransform rt = transform as RectTransform;
            Vector2 size = rt != null ? rt.sizeDelta : new Vector2(360, 200);
            UiUtil.ImageChild(transform, "Bg", new Color(0f, 0f, 0f, 0.35f), Vector2.zero, size);

            RectTransform viewport = UiUtil.Child(transform, "Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(10, 8);
            viewport.offsetMax = new Vector2(-10, -8);
            viewport.gameObject.AddComponent<RectMask2D>();

            _contentRt = UiUtil.Child(viewport, "Content");
            _contentRt.anchorMin = new Vector2(0f, 1f);
            _contentRt.anchorMax = new Vector2(0f, 1f);
            _contentRt.pivot = new Vector2(0.5f, 1f);
            _contentRt.anchoredPosition = Vector2.zero;
            _contentRt.sizeDelta = new Vector2(size.x - 24f, 30f);

            _content = _contentRt.gameObject.AddComponent<Text>();
            _content.font = UiUtil.GetFont();
            _content.fontSize = 20;
            _content.color = new Color(0.85f, 0.9f, 1f);
            _content.alignment = TextAnchor.UpperLeft;
            _content.horizontalOverflow = HorizontalWrapMode.Wrap;
            _content.verticalOverflow = VerticalWrapMode.Overflow;
            _content.raycastTarget = false;

            _scroll = gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = viewport;
            _scroll.content = _contentRt;
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
        }
    }

    // ============================================================
    //  UiUtil：控件族共用的 UGUI 最小构建工具（internal，供本文件与 TweenGroup 使用）
    // ============================================================

    /// <summary>控件族共用构建工具（对齐 ModalDlg/DemoUIBuilder 的最小实现）。</summary>
    public static class UiUtil
    {
        public static RectTransform Child(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        public static Image ImageChild(Transform parent, string name, Color color, Vector2 pos, Vector2 size)
        {
            RectTransform rt = Child(parent, name);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        public static Text LabelChild(Transform parent, string name, string text, int fontSize, Color color,
                                      Vector2 pos, Vector2 size, TextAnchor anchor)
        {
            RectTransform rt = Child(parent, name);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var label = rt.gameObject.AddComponent<Text>();
            label.text = text ?? string.Empty;
            label.font = GetFont();
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = anchor;
            label.raycastTarget = false;
            return label;
        }

        public static Button ButtonChild(Transform parent, string name, string text, int fontSize,
                                         Vector2 pos, Vector2 size)
        {
            RectTransform rt = Child(parent, name);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(0.2f, 0.55f, 0.9f, 1f);

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;

            LabelChild(rt, "Text", text, fontSize, Color.white, Vector2.zero, size, TextAnchor.MiddleCenter);
            return button;
        }

        public static Font GetFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }
    }
}
