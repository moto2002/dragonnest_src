using System;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI
{
    /// <summary>
    /// 副本内 HUD：显示当前副本状态、怪物血条，并提供开始战斗 / 返回主城。
    /// 战斗为自动攻击，由 GameUIFlow 驱动击杀计数与结算。
    /// Prefab 结构：Root/Panel/{Title, Status, HpBg/HpFill, BattleButton, ReturnButton}
    /// </summary>
    public sealed class DungeonWindow : UIWindow
    {
        private Button _returnButton;
        private Button _battleButton;
        private Text _battleLabel;
        private Text _status;
        private Text _title;
        private GameObject _mpRoot;
        private Image _hpFill;
        private GameObject _hpRoot;
        /// <summary>Panel 背景：战斗时隐藏，避免挡住画面中央的玩家与敌人（S4）。</summary>
        private Image _panelBg;
        /// <summary>Root 全屏遮罩：战斗时一并隐藏，让 3D 画面透出。</summary>
        private Image _rootBg;
        /// <summary>返回按钮：战斗中移到右下，避免挡住角色。</summary>
        private RectTransform _returnRect;
        private Vector2 _returnHome;

        /// <summary>MP 条（S3）：Prefab 缺 MpBg 时为空，HUD 仅显示文案。</summary>
        private Image _mpFill;
        private int _playerMp = -1;
        private int _playerMaxMp;

        // 战斗 HUD 组合文案：SetBattleFighting / SetPlayerHp 各自刷新时都保留对方信息
        private int _kills;
        private int _killTarget;
        private int _playerHp = -1;
        private int _playerMaxHp;
        /// <summary>阵亡/结算后冻结战斗文案，避免后续血量刷新把结果文案覆盖回“战斗中”。</summary>
        private bool _battleOver;

        public event Action OnReturn;
        public event Action OnStartBattle;

        public override void OnOpen()
        {
            Transform panel = Root.transform.Find("Panel");
            _panelBg = panel != null ? panel.GetComponent<Image>() : null;
            _rootBg = Root.GetComponent<Image>();
            _returnButton = panel != null ? panel.Find("ReturnButton")?.GetComponent<Button>() : null;
            _returnRect = _returnButton != null ? _returnButton.GetComponent<RectTransform>() : null;
            if (_returnRect != null) _returnHome = _returnRect.anchoredPosition;
            _battleButton = panel != null ? panel.Find("BattleButton")?.GetComponent<Button>() : null;
            _battleLabel = _battleButton != null ? _battleButton.GetComponentInChildren<Text>() : null;
            _status = panel != null ? panel.Find("Status")?.GetComponent<Text>() : null;
            _title = panel != null ? panel.Find("Title")?.GetComponent<Text>() : null;

            Transform hpBg = panel != null ? panel.Find("HpBg") : null;
            _hpRoot = hpBg != null ? hpBg.gameObject : null;
            _hpFill = hpBg != null ? hpBg.Find("HpFill")?.GetComponent<Image>() : null;

            Transform mpBg = panel != null ? panel.Find("MpBg") : null;
            _mpFill = mpBg != null ? mpBg.Find("MpFill")?.GetComponent<Image>() : null;
            _mpRoot = mpBg != null ? mpBg.gameObject : null;

            if (_returnButton != null) _returnButton.onClick.AddListener(HandleReturn);
            if (_battleButton != null) _battleButton.onClick.AddListener(HandleBattle);

            SetBattleIdle();
        }

        public override void OnClose()
        {
            if (_returnButton != null) _returnButton.onClick.RemoveListener(HandleReturn);
            if (_battleButton != null) _battleButton.onClick.RemoveListener(HandleBattle);
        }

        public void SetStatus(string text)
        {
            if (_status != null) _status.text = text ?? string.Empty;
        }

        /// <summary>未开始：显示“开始战斗”，隐藏血条。</summary>
        public void SetBattleIdle()
        {
            _battleOver = false;
            if (_battleButton != null)
            {
                _battleButton.gameObject.SetActive(true);
                if (_battleLabel != null) _battleLabel.text = "开始战斗";
            }
            if (_hpRoot != null) _hpRoot.SetActive(false);
            if (_panelBg != null) _panelBg.enabled = true;
            if (_rootBg != null) _rootBg.enabled = true;
            if (_returnRect != null) _returnRect.anchoredPosition = _returnHome;
            ShowPanelChrome(true);
            _kills = 0;
            _playerHp = -1;
            _playerMp = -1;
        }

        /// <summary>战斗中：隐藏“开始战斗”，显示血条并刷新击杀进度。</summary>
        public void SetBattleFighting(int kills, int target, int hp, int maxHp)
        {
            _battleOver = false;
            if (_battleButton != null) _battleButton.gameObject.SetActive(false);
            if (_hpRoot != null) _hpRoot.SetActive(true);
            // 战斗时隐藏两层背景，让 3D 画面透出（S4）
            if (_panelBg != null) _panelBg.enabled = false;
            if (_rootBg != null) _rootBg.enabled = false;
            if (_returnRect != null) _returnRect.anchoredPosition = new Vector2(320f, -180f);

            // 战斗 HUD 交给 XBattleFeedbackUI（原版布局）：副本面板文案/血条/按钮全部隐藏
            if (_status != null) _status.gameObject.SetActive(false);
            if (_hpRoot != null) _hpRoot.SetActive(false);
            if (_returnButton != null) _returnButton.gameObject.SetActive(false);
            ShowPanelChrome(false);

            _kills = kills;
            _killTarget = target;
            SetEnemyHp(hp, maxHp);
            RefreshFightingStatus();
        }

        /// <summary>副本面板文字/按钮显隐（战斗外的状态恢复用）。</summary>
        private void ShowPanelChrome(bool visible)
        {
            if (_title != null) _title.gameObject.SetActive(visible);
            if (_status != null) _status.gameObject.SetActive(visible);
            if (_returnButton != null) _returnButton.gameObject.SetActive(visible);
            if (_mpRoot != null) _mpRoot.SetActive(visible);
        }

        /// <summary>玩家血量（HUD 文案）：与击杀进度共同展示。</summary>
        public void SetPlayerHp(int hp, int maxHp)
        {
            _playerHp = hp;
            _playerMaxHp = maxHp;
            RefreshFightingStatus();
        }

        /// <summary>玩家 MP（HUD 文案 + MP 条填充，S3）。</summary>
        public void SetPlayerMp(int mp, int maxMp)
        {
            _playerMp = mp;
            _playerMaxMp = maxMp;
            if (_mpFill != null) _mpFill.fillAmount = maxMp > 0 ? Mathf.Clamp01((float)mp / maxMp) : 0f;
            RefreshFightingStatus();
        }

        /// <summary>玩家阵亡：恢复战斗按钮（复活再战），隐藏血条。</summary>
        public void SetBattleDefeated(string status)
        {
            _battleOver = true;
            if (_battleButton != null)
            {
                _battleButton.gameObject.SetActive(true);
                if (_battleLabel != null) _battleLabel.text = "复活再战";
            }
            if (_hpRoot != null) _hpRoot.SetActive(false);
            if (_panelBg != null) _panelBg.enabled = true;
            if (_rootBg != null) _rootBg.enabled = true;
            if (_returnRect != null) _returnRect.anchoredPosition = _returnHome;
            SetStatus(status);
            ShowPanelChrome(true);
        }

        /// <summary>结算：隐藏战斗按钮与血条，只保留返回。</summary>
        public void SetBattleSettled(string status)
        {
            _battleOver = true;
            if (_battleButton != null) _battleButton.gameObject.SetActive(false);
            SetEnemyHp(0, 1);
            if (_hpRoot != null) _hpRoot.SetActive(false);
            if (_panelBg != null) _panelBg.enabled = true;
            if (_rootBg != null) _rootBg.enabled = true;
            if (_returnRect != null) _returnRect.anchoredPosition = _returnHome;
            SetStatus(status);
            ShowPanelChrome(true);
        }

        private void RefreshFightingStatus()
        {
            if (_battleOver) return;
            string text = "战斗进行中：击杀 " + _kills + "/" + _killTarget;
            if (_playerHp >= 0) text += " · 玩家 HP " + _playerHp + "/" + _playerMaxHp;
            if (_playerMp >= 0) text += " · MP " + _playerMp + "/" + _playerMaxMp;
            SetStatus(text);
        }

        /// <summary>刷新当前目标血量条（0..1）。</summary>
        public void SetEnemyHp(int hp, int maxHp)
        {
            if (_hpFill == null) return;

            _hpFill.fillAmount = maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) : 0f;
        }

        /// <summary>无 UI 环境下模拟点击返回。</summary>
        public void ClickReturn() => HandleReturn();

        /// <summary>无 UI 环境下模拟点击开始战斗。</summary>
        public void ClickBattle() => HandleBattle();

        private void HandleReturn() => OnReturn?.Invoke();
        private void HandleBattle() => OnStartBattle?.Invoke();
    }
}
