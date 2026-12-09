using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.UI;

namespace GameUI.EditorTools
{
    /// <summary>
    /// 生成业务 UI 的示例 Prefab（LoginWindow / MainWindow / BagWindow）。
    /// 菜单：Tools/Build Demo UI Prefabs
    ///
    /// 生成位置：Assets/Resources/UI/*.prefab
    /// 运行时 GameUIFlow 通过 Resources.Load 加载并注册到 UIMgr。
    /// </summary>
    public static class DemoUIBuilder
    {
        private const string ResourceDir = "Assets/Resources/UI";

        [MenuItem("Tools/Build Demo UI Prefabs")]
        public static void BuildAll()
        {
            EnsureFolder("Assets", "Resources");
            EnsureFolder("Assets/Resources", "UI");

            BuildLogin();
            BuildMain();
            BuildBag();
            BuildShop();
            BuildTask();
            BuildDungeon();
            BuildLoading();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[DemoUIBuilder] 已生成 " + ResourceDir + " 下的 7 个窗口 Prefab");
        }

        // ============================================================
        //  七个窗口
        // ============================================================

        private static void BuildLogin()
        {
            GameObject root = CreateRoot("LoginWindow", new Vector2(800, 480), new Color(0f, 0f, 0f, 0.75f));
            Image panel = Panel(root.transform, "Panel", new Vector2(800, 480), new Color(0.08f, 0.1f, 0.14f, 0.95f));

            Label(panel.transform, "Title", "DragonNest · 登录", 36, Color.white,
                  new Vector2(0, 170), new Vector2(600, 60), "ui.title.login");
            InputFieldEx(panel.transform, "Account", new Vector2(0, 40), new Vector2(420, 56));
            ButtonEx(panel.transform, "LoginButton", "进入游戏", new Vector2(0, -60), new Vector2(300, 64), "ui.login");
            ButtonEx(panel.transform, "GuestButton", "游客登录", new Vector2(0, -140), new Vector2(300, 56), "ui.guest_login");
            Label(panel.transform, "Tip", "", 20, new Color(1f, 0.55f, 0.4f),
                  new Vector2(0, -210), new Vector2(600, 40));

            Save(root, "LoginWindow");
        }

        private static void BuildMain()
        {
            GameObject root = CreateRoot("MainWindow", new Vector2(1920, 1080), new Color(0f, 0f, 0f, 0f));
            root.GetComponent<Image>().raycastTarget = false;

            Image top = Panel(root.transform, "TopBar", new Vector2(1920, 90), new Color(0f, 0f, 0f, 0.55f));
            RectTransform topRt = top.rectTransform;
            topRt.anchorMin = new Vector2(0.5f, 1f);
            topRt.anchorMax = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = new Vector2(0, -45);

            Label(topRt, "NameText", "玩家", 26, Color.white, new Vector2(-700, 0), new Vector2(300, 50), "ui.player");
            Label(topRt, "LevelText", "Lv.1", 26, Color.yellow, new Vector2(-450, 0), new Vector2(200, 50));
            Label(topRt, "DiamondText", "钻石: 0", 26, new Color(0.4f, 0.9f, 1f), new Vector2(-150, 0), new Vector2(260, 50));
            Label(topRt, "StatusText", "离线", 24, new Color(0.7f, 1f, 0.7f), new Vector2(700, 0), new Vector2(360, 50));
            Label(topRt, "DeviceText", "外设: -", 22, new Color(0.8f, 0.88f, 1f), new Vector2(330, 0), new Vector2(300, 50));

            RectTransform funcs = Child(root.transform, "Functions");
            funcs.anchorMin = new Vector2(0.5f, 0f);
            funcs.anchorMax = new Vector2(0.5f, 0f);
            funcs.anchoredPosition = new Vector2(0, 90);
            funcs.sizeDelta = new Vector2(1800, 100);

            ButtonEx(funcs, "BagButton", "背包", new Vector2(-750, 0), new Vector2(180, 70), "ui.bag");
            ButtonEx(funcs, "ShopButton", "商店", new Vector2(-450, 0), new Vector2(180, 70), "ui.shop");
            ButtonEx(funcs, "TaskButton", "任务", new Vector2(-150, 0), new Vector2(180, 70), "ui.task");
            ButtonEx(funcs, "ActivityButton", "活动", new Vector2(150, 0), new Vector2(180, 70), "ui.activity");
            ButtonEx(funcs, "SceneButton", "副本", new Vector2(450, 0), new Vector2(180, 70), "ui.dungeon");
            ButtonEx(funcs, "LogoutButton", "退出登录", new Vector2(750, 0), new Vector2(180, 70), "ui.logout");

            Save(root, "MainWindow");
        }

        private static void BuildBag()
        {
            GameObject root = CreateRoot("BagWindow", new Vector2(600, 420), new Color(0f, 0f, 0f, 0.6f));
            Image panel = Panel(root.transform, "Panel", new Vector2(600, 420), new Color(0.1f, 0.12f, 0.16f, 0.97f));

            Label(panel.transform, "Title", "背包", 32, Color.white, new Vector2(0, 160), new Vector2(400, 60), "ui.title.bag");
            Label(panel.transform, "Empty", "（背包为空）", 24, new Color(1f, 1f, 1f, 0.6f),
                  new Vector2(0, 90), new Vector2(500, 60), "ui.bag_empty");

            // 三行物品由 Lua 填充；默认隐藏，C# 打开时保持"空背包"
            Label(panel.transform, "Item1", "", 22, Color.white, new Vector2(0, 40), new Vector2(480, 40))
                .gameObject.SetActive(false);
            Label(panel.transform, "Item2", "", 22, Color.white, new Vector2(0, -10), new Vector2(480, 40))
                .gameObject.SetActive(false);
            Label(panel.transform, "Item3", "", 22, Color.white, new Vector2(0, -60), new Vector2(480, 40))
                .gameObject.SetActive(false);

            ButtonEx(panel.transform, "CloseButton", "关闭", new Vector2(0, -150), new Vector2(200, 60), "ui.close");

            Save(root, "BagWindow");
        }

        private static void BuildShop()
        {
            GameObject root = CreateRoot("ShopWindow", new Vector2(600, 460), new Color(0f, 0f, 0f, 0.6f));
            Image panel = Panel(root.transform, "Panel", new Vector2(600, 460), new Color(0.1f, 0.12f, 0.16f, 0.97f));

            Label(panel.transform, "Title", "商店", 32, Color.white, new Vector2(0, 190), new Vector2(400, 60), "ui.title.shop");

            ItemRow(panel.transform, 1, 110);
            ItemRow(panel.transform, 2, 50);
            ItemRow(panel.transform, 3, -10);

            Label(panel.transform, "Tip", "", 20, new Color(0.6f, 1f, 0.6f),
                  new Vector2(0, -85), new Vector2(500, 40));
            ButtonEx(panel.transform, "CloseButton", "关闭", new Vector2(0, -170), new Vector2(200, 56), "ui.close");

            Save(root, "ShopWindow");
        }

        private static void ItemRow(Transform parent, int index, float y)
        {
            Label(parent, "Item" + index, "商品 " + index, 22, Color.white,
                  new Vector2(-90, y), new Vector2(280, 40));
            ButtonEx(parent, "Buy" + index, "购买", new Vector2(150, y), new Vector2(120, 46), "ui.buy");
        }

        private static void BuildTask()
        {
            GameObject root = CreateRoot("TaskWindow", new Vector2(600, 460), new Color(0f, 0f, 0f, 0.6f));
            Image panel = Panel(root.transform, "Panel", new Vector2(600, 460), new Color(0.1f, 0.12f, 0.16f, 0.97f));

            Label(panel.transform, "Title", "任务", 32, Color.white, new Vector2(0, 190), new Vector2(400, 60), "ui.title.task");

            TaskRow(panel.transform, 1, 110);
            TaskRow(panel.transform, 2, 50);
            TaskRow(panel.transform, 3, -10);

            Label(panel.transform, "Tip", "", 20, new Color(0.6f, 1f, 0.6f),
                  new Vector2(0, -85), new Vector2(500, 40));
            ButtonEx(panel.transform, "CloseButton", "关闭", new Vector2(0, -170), new Vector2(200, 56), "ui.close");

            Save(root, "TaskWindow");
        }

        private static void TaskRow(Transform parent, int index, float y)
        {
            Label(parent, "Item" + index, "任务 " + index, 22, Color.white,
                  new Vector2(-90, y), new Vector2(280, 40));
            ButtonEx(parent, "Claim" + index, "领取", new Vector2(150, y), new Vector2(120, 46), "ui.claim");
        }

        private static void BuildDungeon()
        {
            GameObject root = CreateRoot("DungeonWindow", new Vector2(800, 420), new Color(0f, 0f, 0f, 0.55f));
            Image panel = Panel(root.transform, "Panel", new Vector2(800, 420), new Color(0.08f, 0.1f, 0.14f, 0.95f));

            Label(panel.transform, "Title", "副本入口", 34, Color.white, new Vector2(0, 150), new Vector2(500, 60), "ui.title.dungeon");
            Label(panel.transform, "Status", "已进入副本场景", 24, new Color(0.7f, 1f, 0.7f),
                  new Vector2(0, 95), new Vector2(640, 50));

            // 怪物血条（战斗中显示，自动攻击扣血）
            Image hpBg = Panel(panel.transform, "HpBg", new Vector2(560, 20), new Color(1f, 1f, 1f, 0.15f));
            hpBg.rectTransform.anchoredPosition = new Vector2(0, 45);

            RectTransform hpFillRt = Child(hpBg.transform, "HpFill");
            hpFillRt.anchorMin = Vector2.zero;
            hpFillRt.anchorMax = Vector2.one;
            hpFillRt.offsetMin = new Vector2(2, 2);
            hpFillRt.offsetMax = new Vector2(-2, -2);

            var hpFill = hpFillRt.gameObject.AddComponent<Image>();
            hpFill.color = new Color(0.9f, 0.35f, 0.35f, 1f);
            hpFill.type = Image.Type.Filled;
            hpFill.fillMethod = Image.FillMethod.Horizontal;
            hpFill.fillAmount = 1f;

            // MP 条（S3）：位于血条下方，战斗 HUD 文案与填充同步
            Image mpBg = Panel(panel.transform, "MpBg", new Vector2(560, 14), new Color(1f, 1f, 1f, 0.15f));
            mpBg.rectTransform.anchoredPosition = new Vector2(0, 22);

            RectTransform mpFillRt = Child(mpBg.transform, "MpFill");
            mpFillRt.anchorMin = Vector2.zero;
            mpFillRt.anchorMax = Vector2.one;
            mpFillRt.offsetMin = new Vector2(2, 2);
            mpFillRt.offsetMax = new Vector2(-2, -2);

            var mpFill = mpFillRt.gameObject.AddComponent<Image>();
            mpFill.color = new Color(0.25f, 0.6f, 1f, 1f);
            mpFill.type = Image.Type.Filled;
            mpFill.fillMethod = Image.FillMethod.Horizontal;
            mpFill.fillAmount = 1f;

            ButtonEx(panel.transform, "BattleButton", "开始战斗", new Vector2(0, -30), new Vector2(260, 56), "ui.start_battle");
            ButtonEx(panel.transform, "ReturnButton", "返回主城", new Vector2(0, -110), new Vector2(300, 56), "ui.return_town");

            Save(root, "DungeonWindow");
        }

        private static void BuildLoading()
        {
            GameObject root = CreateRoot("LoadingWindow", new Vector2(1920, 1080), new Color(0f, 0f, 0f, 0.8f));
            root.GetComponent<Image>().raycastTarget = true;

            Image panel = Panel(root.transform, "Panel", new Vector2(700, 260), new Color(0.08f, 0.1f, 0.14f, 0.98f));
            Label(panel.transform, "Title", "正在加载…", 30, Color.white, new Vector2(0, 80), new Vector2(600, 50), "ui.loading");

            Image barBg = Panel(panel.transform, "BarBg", new Vector2(560, 24), new Color(1f, 1f, 1f, 0.15f));
            barBg.rectTransform.anchoredPosition = new Vector2(0, 10);

            RectTransform fillRt = Child(barBg.transform, "BarFill");
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2, 2);
            fillRt.offsetMax = new Vector2(-2, -2);

            var fill = fillRt.gameObject.AddComponent<Image>();
            fill.color = new Color(0.3f, 0.8f, 1f, 1f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0f;

            Label(panel.transform, "Status", "准备中…", 20, new Color(0.8f, 0.9f, 1f),
                  new Vector2(0, -60), new Vector2(600, 40));

            // P9-1.4：下载确认弹窗（版本号 + 包体大小 + 确认/取消），默认隐藏
            Image confirm = Panel(root.transform, "ConfirmDialog", new Vector2(560, 300), new Color(0.12f, 0.14f, 0.2f, 0.98f));
            Label(confirm.transform, "Title", "发现新版本", 28, Color.white, new Vector2(0, 100), new Vector2(500, 50), "ui.new_version");
            Label(confirm.transform, "VersionText", "版本: -", 24, new Color(0.7f, 0.9f, 1f), new Vector2(0, 40), new Vector2(500, 40));
            Label(confirm.transform, "SizeText", "需下载: -", 24, Color.white, new Vector2(0, 0), new Vector2(500, 40));
            ButtonEx(confirm.transform, "OK", "确认下载", new Vector2(-130, -90), new Vector2(220, 60), "ui.confirm_download");
            ButtonEx(confirm.transform, "Cancel", "取消", new Vector2(130, -90), new Vector2(220, 60), "ui.cancel");
            confirm.gameObject.SetActive(false);

            // P9-1.4：失败弹窗（原因 + 重试），默认隐藏
            Image error = Panel(root.transform, "ErrorDialog", new Vector2(560, 260), new Color(0.25f, 0.1f, 0.1f, 0.98f));
            Label(error.transform, "Title", "更新失败", 28, new Color(1f, 0.6f, 0.5f), new Vector2(0, 70), new Vector2(500, 50), "ui.update_failed");
            Label(error.transform, "ReasonText", "-", 22, Color.white, new Vector2(0, 15), new Vector2(500, 60));
            ButtonEx(error.transform, "Retry", "重试", new Vector2(0, -70), new Vector2(220, 60), "ui.retry");
            error.gameObject.SetActive(false);

            Save(root, "LoadingWindow");
        }

        // ============================================================
        //  控件构造
        // ============================================================

        private static GameObject CreateRoot(string name, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = color;
            return go;
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static Image Panel(Transform parent, string name, Vector2 size, Color color)
        {
            RectTransform rt = Child(parent, name);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            rt.sizeDelta = size;
            return image;
        }

        private static Text Label(Transform parent, string name, string text, int fontSize, Color color,
                                  Vector2 position, Vector2 size, string localizeKey = null)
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

            // P9-3.3：key 取词，运行时随语言切换即时刷新
            if (!string.IsNullOrEmpty(localizeKey))
            {
                var loc = rt.gameObject.AddComponent<UILocalize>();
                loc.Key = localizeKey;
            }
            return label;
        }

        private static Button ButtonEx(Transform parent, string name, string text, Vector2 position, Vector2 size,
                                       string localizeKey = null)
        {
            RectTransform rt = Child(parent, name);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = new Color(0.2f, 0.55f, 0.9f, 1f);
            rt.sizeDelta = size;
            rt.anchoredPosition = position;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Label(rt, "Text", text, 24, Color.white, Vector2.zero, size, localizeKey);
            return button;
        }

        private static InputField InputFieldEx(Transform parent, string name, Vector2 position, Vector2 size)
        {
            RectTransform rt = Child(parent, name);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0.12f);
            rt.sizeDelta = size;
            rt.anchoredPosition = position;

            RectTransform textRt = Child(rt, "Text");
            var text = textRt.gameObject.AddComponent<Text>();
            text.font = GetFont();
            text.fontSize = 22;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            Stretch(textRt, new Vector2(12, 4), new Vector2(-12, -4));

            RectTransform placeholderRt = Child(rt, "Placeholder");
            var placeholder = placeholderRt.gameObject.AddComponent<Text>();
            placeholder.text = "请输入账号";
            placeholder.font = GetFont();
            placeholder.fontSize = 22;
            placeholder.color = new Color(1f, 1f, 1f, 0.4f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            Stretch(placeholderRt, new Vector2(12, 4), new Vector2(-12, -4));

            var input = rt.gameObject.AddComponent<InputField>();
            input.textComponent = text;
            input.placeholder = placeholder;
            return input;
        }

        private static void Stretch(RectTransform rt, Vector2 minOffset, Vector2 maxOffset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = minOffset;
            rt.offsetMax = maxOffset;
        }

        private static Font GetFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return font;
        }

        // ============================================================
        //  保存
        // ============================================================

        private static void Save(GameObject root, string name)
        {
            string path = ResourceDir + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
