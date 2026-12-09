using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.Core;

namespace NewFramework.UI
{
    /// <summary>
    /// 模态确认框（对应原版 IModalDlg）。
    ///
    /// Show(title, content, onOk, onCancel)：全屏遮罩 + 面板（标题 / 正文 / 确定 / 取消），
    /// 点击任一按钮自动关闭并回调对应 Action（可空）。同一时间只保留一个实例。
    /// 运行时动态构建 UGUI，不需要 Prefab；挂在 UIMgr 的 Popup 层。
    /// </summary>
    public static class ModalDlg
    {
        private const string DlgName = "[ModalDlg]";
        private static GameObject _current;

        /// <summary>弹出确认框。onOk / onCancel 可为 null（只展示，点击后关闭）。</summary>
        public static GameObject Show(string title, string content, Action onOk, Action onCancel)
        {
            Close();

            Transform layer = UIMgr.singleton.GetLayer(UILayer.Popup);
            if (layer == null)
            {
                XDebug.singleton.AddWarningLog("[ModalDlg] Popup 层不存在（UIMgr 未初始化）");
                return null;
            }

            // 全屏遮罩（拦住点击）
            GameObject root = new GameObject(DlgName, typeof(RectTransform), typeof(Image));
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.SetParent(layer, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

            // 中央面板
            RectTransform panel = Child(rt, "Panel");
            panel.sizeDelta = new Vector2(560, 320);
            panel.anchoredPosition = Vector2.zero;
            panel.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.14f, 0.2f, 0.98f);

            Label(panel, "Title", title, 30, Color.white, new Vector2(0, 110), new Vector2(500, 50));
            Label(panel, "Content", content, 24, new Color(0.85f, 0.9f, 1f), new Vector2(0, 30), new Vector2(500, 90));

            Button ok = ButtonEx(panel, "OkButton", "确定", new Vector2(-130, -100), new Vector2(220, 60));
            Button cancel = ButtonEx(panel, "CancelButton", "取消", new Vector2(130, -100), new Vector2(220, 60));

            _current = root;
            ok.onClick.AddListener(delegate
            {
                Close();
                if (onOk != null) onOk();
            });
            cancel.onClick.AddListener(delegate
            {
                Close();
                if (onCancel != null) onCancel();
            });
            return root;
        }

        /// <summary>关闭当前确认框（无实例则无操作）。</summary>
        public static void Close()
        {
            if (_current != null)
            {
                UnityEngine.Object.Destroy(_current);
                _current = null;
            }
        }

        public static bool IsShowing => _current != null;

        // ============================================================
        //  UGUI 动态构建（与 DemoUIBuilder 同款最小实现）
        // ============================================================

        private static RectTransform Child(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static Text Label(RectTransform parent, string name, string text, int fontSize, Color color,
                                  Vector2 position, Vector2 size)
        {
            RectTransform rt = Child(parent, name);
            var label = rt.gameObject.AddComponent<Text>();
            label.text = text;
            label.font = GetFont();
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return label;
        }

        private static Button ButtonEx(RectTransform parent, string name, string text, Vector2 position, Vector2 size)
        {
            RectTransform rt = Child(parent, name);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = new Color(0.2f, 0.55f, 0.9f, 1f);
            rt.sizeDelta = size;
            rt.anchoredPosition = position;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Label(rt, "Text", text, 24, Color.white, Vector2.zero, size);
            return button;
        }

        private static Font GetFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }
    }

    /// <summary>
    /// Toast 轻提示（对应原版 IUiUtility 的浮层提示）。挂在 UIMgr 的 Toast 层，
    /// 显示 duration 秒后自动销毁；重复调用先销毁上一条。
    /// </summary>
    public static class Toast
    {
        private const string ToastName = "[Toast]";
        private static GameObject _current;

        public static void Show(string message, float duration = 2f)
        {
            Hide();

            Transform layer = UIMgr.singleton.GetLayer(UILayer.Toast);
            if (layer == null)
            {
                XDebug.singleton.AddWarningLog("[Toast] Toast 层不存在（UIMgr 未初始化）");
                return;
            }

            var go = new GameObject(ToastName, typeof(RectTransform), typeof(Text));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(layer, false);
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0, -120);
            rt.sizeDelta = new Vector2(900, 60);

            Text label = go.GetComponent<Text>();
            label.text = message ?? string.Empty;
            label.font = GetFont();
            label.fontSize = 26;
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;

            _current = go;
            UnityEngine.Object.Destroy(go, duration);
        }

        public static void Hide()
        {
            if (_current != null)
            {
                UnityEngine.Object.Destroy(_current);
                _current = null;
            }
        }

        private static Font GetFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }
    }
}
