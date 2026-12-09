using UnityEngine;
using UnityEngine.UI;

namespace NewFramework.UI
{
    /// <summary>
    /// 本地化取词组件：挂在带 Text 的节点上（或其子节点 "Text"，覆盖按钮模板），
    /// 使能时按 Key 取词写入文本，并订阅语言切换事件——运行时切换语言，
    /// 已打开窗口的文本即时刷新，无需重启。
    /// </summary>
    public class UILocalize : MonoBehaviour
    {
        /// <summary>字符串表词条 key（如 ui.task）。</summary>
        public string Key;

        private Text _text;

        private void OnEnable()
        {
            Localization.singleton.LanguageChanged += OnLanguageChanged;
            Apply();
        }

        private void OnDisable()
        {
            Localization.singleton.LanguageChanged -= OnLanguageChanged;
        }

        private void OnLanguageChanged(string lang)
        {
            Apply();
        }

        private void Apply()
        {
            if (_text == null)
            {
                _text = GetComponent<Text>();
                if (_text == null)
                {
                    Transform child = transform.Find("Text");
                    if (child != null) _text = child.GetComponent<Text>();
                }
            }
            if (_text == null || string.IsNullOrEmpty(Key)) return;

            _text.text = Localization.GetString(Key);
        }
    }
}
