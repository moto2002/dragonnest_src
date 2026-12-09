using UnityEngine;
using UnityEngine.UI;

namespace NewFramework.Business
{
    /// <summary>
    /// 业务域清单视图（P9-6.1）：运行时用 UGUI 构建，不依赖 Prefab。
    ///
    /// 端到端链路：生成表 → IXxxService.Load → BusinessEntryView → 本视图按域渲染。
    /// 只读展示，点击/写操作留给 P9-6.2 的具体业务窗口。
    /// </summary>
    public sealed class BusinessDomainMapView
    {
        private const int MaxEntriesPerDomain = 2;

        private GameObject _root;

        /// <summary>已渲染的域标题行数。</summary>
        public int DomainRowCount { get; private set; }

        /// <summary>已渲染的条目行数。</summary>
        public int EntryRowCount { get; private set; }

        public bool IsClosed => _root == null;

        public static BusinessDomainMapView Build(BusinessDomainRegistry registry, Transform parent)
        {
            var view = new BusinessDomainMapView();
            view.BuildInternal(registry, parent);
            return view;
        }

        public void Close()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
        }

        private void BuildInternal(BusinessDomainRegistry registry, Transform parent)
        {
            _root = new GameObject("[BusinessDomainMap]", typeof(RectTransform), typeof(Image));
            RectTransform rootRect = _root.GetComponent<RectTransform>();
            rootRect.SetParent(parent, false);
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(980f, 920f);
            rootRect.anchoredPosition = Vector2.zero;
            _root.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.11f, 0.96f);

            CreateTitle(rootRect);
            RectTransform content = CreateContent(rootRect);

            if (registry == null || BusinessDomainCatalog.All == null) return;

            for (int i = 0; i < BusinessDomainCatalog.All.Count; i++)
            {
                BusinessDomainInfo info = BusinessDomainCatalog.All[i];
                IBusinessDomainService service = registry.Get(info.Domain);
                int count = service != null ? service.Count : 0;

                DomainRowCount++;
                CreateRow(content, info.Name + "  " + info.InterfaceName + "  ·  " + count + " 条",
                    18, new Color(0.55f, 0.85f, 1f, 1f), 26f);

                if (service == null) continue;

                int shown = 0;
                for (int j = 0; j < service.Entries.Count && shown < MaxEntriesPerDomain; j++, shown++)
                {
                    BusinessEntryView entry = service.Entries[j];
                    string line = "    · " + entry.Title;
                    if (!string.IsNullOrEmpty(entry.Subtitle)) line += "  —  " + entry.Subtitle;
                    CreateRow(content, line, 15, new Color(0.82f, 0.86f, 0.92f, 1f), 22f);
                    EntryRowCount++;
                }
            }
        }

        private static void CreateTitle(RectTransform parent)
        {
            var go = new GameObject("Title", typeof(RectTransform), typeof(Text));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(24f, -56f);
            rect.offsetMax = new Vector2(-24f, -12f);

            Text text = go.GetComponent<Text>();
            text.font = GetFont();
            text.fontSize = 28;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.text = "业务域分级 · P9-6.1（17 域 / 275 类）";
        }

        private static RectTransform CreateContent(RectTransform parent)
        {
            var go = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(24f, 24f);
            rect.offsetMax = new Vector2(-24f, -64f);

            VerticalLayoutGroup layout = go.GetComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.spacing = 2f;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            ContentSizeFitter fitter = go.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return rect;
        }

        private static void CreateRow(RectTransform parent, string value, int fontSize, Color color, float height)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            Text text = go.GetComponent<Text>();
            text.font = GetFont();
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = value;

            LayoutElement element = go.GetComponent<LayoutElement>();
            element.minHeight = height;
            element.preferredHeight = height;
        }

        private static Font GetFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }
    }
}
