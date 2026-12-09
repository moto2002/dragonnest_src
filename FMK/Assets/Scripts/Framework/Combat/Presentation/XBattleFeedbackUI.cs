using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using NewFramework.OriginalRes;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// 战斗反馈 UI（P9-4.11）：伤害飘字（普通/暴击）、世界血条、受击提示、技能冷却/图标。
    ///
    /// 独立于 DungeonWindow HUD：自建 ScreenSpaceOverlay Canvas（sortingOrder=500），
    /// 不改动副本 HUD 层级，避免互相覆盖。
    /// </summary>
    public sealed class XBattleFeedbackUI : MonoBehaviour
    {
        private sealed class DamageEntry
        {
            public RectTransform Rect;
            public Text Text;
            public Color Color;
            public float Elapsed;
            public float Life;

            /// <summary>暴击：描边更重 + 出生缩放弹一下。</summary>
            public bool Critical;
        }

        private sealed class HpBarEntry
        {
            public RectTransform Root;
            public Image Fill;
            public Vector3 WorldPosition;
            public float Hp;
            public float MaxHp;
        }

        public float DamageTextLifetime = 1f;
        public float HitTextLifetime = 0.7f;

        private readonly List<DamageEntry> _damageTexts = new List<DamageEntry>();
        private readonly Dictionary<int, HpBarEntry> _hpBars = new Dictionary<int, HpBarEntry>();

        private RectTransform _root;
        private Text _hitText;
        private float _hitElapsed;
        private Image _flash;
        private float _flashElapsed;

        private RectTransform _skillRoot;

        /// <summary>底部技能条容器（普攻大槽 + 6 职业槽横向排列）。</summary>
        private RectTransform _skillBarRoot;

        private Image _skillFill;
        private Image _skillIcon;
        private Text _skillText;
        private float _skillRemaining;
        private float _skillTotal;

        /// <summary>连招段位点（P9-4.73）：主槽下缘 3 点，指示三段连招推进。</summary>
        private Image[] _comboDots;
        public int ComboStep { get; private set; } = -1;

        /// <summary>主槽闪光状态（P9-4.67）：基色 + 倒计时 + 上帧剩余（归零边沿检测）。</summary>
        private Color _skillTint = new Color(0.25f, 0.55f, 1f, 0.8f);
        private float _skillFlash;
        private float _skillPrevRemaining;

        /// <summary>P9-4.52 职业技能 6 槽（原版底部技能条横排，程序化占位同主槽模式）。</summary>
        private RectTransform[] _classSkillRoots;
        private Image[] _classSkillFills;
        private Image[] _classSkillIcons;
        private Text[] _classSkillTexts;

        /// <summary>键位角标 1~6（P9-4.59）。</summary>
        private Text[] _classSkillKeyTexts;

        /// <summary>图标染色（闪光结束恢复用）与 CD 结束闪光倒计时（P9-4.59）。</summary>
        private readonly Color[] _classSkillTints = new Color[6];
        private readonly float[] _classFlash = new float[6];
        private readonly float[] _classPrevRemaining = new float[6];
        private const float ClassFlashDuration = 0.3f;

        private readonly float[] _classRemaining = new float[6];
        private readonly float[] _classTotal = new float[6];

        /// <summary>按压反馈（P9-4.69）：释放成功槽位 0.85→1 回弹。</summary>
        private RectTransform _pressTarget;
        private float _pressElapsed;
        public const float PressDuration = 0.15f;

        /// <summary>当前按压中的槽位（-1 主槽 0~5 职业槽，-2 无；测试断言用）。</summary>
        public int ActivePressSlot { get; private set; } = -2;

        /// <summary>冷却被拒抖动（P9-4.71）：槽位左右摆 0.18s。</summary>
        private RectTransform _shakeTarget;
        private Vector2 _shakeBase;
        private float _shakeElapsed;
        public const float ShakeDuration = 0.18f;

        /// <summary>当前抖动中的槽位（-1 主槽 0~5 职业槽，-2 无；测试断言用）。</summary>
        public int ActiveShakeSlot { get; private set; } = -2;

        /// <summary>技能名浮现（P9-4.71）：释放成功时主槽上方 0.8s 上飘淡出。</summary>
        private Text _skillLabel;
        private float _skillLabelElapsed;

        // QTE 接续提示（原版 QTE_Key）：窗口激活常驻、消失隐藏
        private Text _qteHint;
        private string _qteHintText;
        public const float SkillLabelLifetime = 0.8f;

        // 大招黑幕（原版 SolidBlack/Solid_End）：Ultra 演出期间全屏黑色遮罩，
        // 0.2s 淡入 → 保持 → 末段 0.4s 淡出；不拦截点击
        private Image _curtain;
        private float _curtainElapsed;
        private float _curtainDuration;
        public const float CurtainFadeIn = 0.2f;
        public const float CurtainFadeOut = 0.4f;

        /// <summary>黑幕是否在展示中（测试断言用）。</summary>
        public bool IsSolidCurtainActive => _curtain != null && _curtain.gameObject.activeSelf;

        /// <summary>黑幕当前透明度 0~1（测试断言用）。</summary>
        public float SolidCurtainAlpha => _curtain != null ? _curtain.color.a : 0f;

        /// <summary>
        /// 黑幕透明度曲线（纯函数，可单测）：淡入包络（CurtainFadeIn 线性升）与
        /// 淡出包络（末段 CurtainFadeOut 线性降）取小者——窗口重叠或时长过短时
        /// 自动退化，结束必归零不悬挂。
        /// </summary>
        public static float CurtainAlphaAt(float elapsed, float duration)
        {
            if (duration <= 0f || elapsed <= 0f || elapsed >= duration) return 0f;
            float fadeIn = Mathf.Min(1f, elapsed / CurtainFadeIn);
            float fadeOut = Mathf.Min(1f, (duration - elapsed) / CurtainFadeOut);
            return Mathf.Min(fadeIn, fadeOut);
        }

        /// <summary>当前展示的技能名（未展示为 null；测试断言用）。</summary>
        public string SkillLabelText => _skillLabel != null && _skillLabel.gameObject.activeSelf ? _skillLabel.text : null;

        private RectTransform _buffRoot;
        private readonly List<GameObject> _buffIcons = new List<GameObject>();

        // ============================================================
        //  原版风格战斗 HUD（S6）：左下玩家状态、顶部目标条、右上返回
        // ============================================================

        /// <summary>左下角玩家头像/等级/HP/MP。</summary>
        private Image _portraitBg;
        private Text _portraitText;
        private Text _levelText;
        private Text _hpLabel;
        private Text _mpLabel;
        private Image _hpFill;
        private Image _mpFill;
        private float _hpCur;
        private float _hpMax;
        private float _mpCur;
        private float _mpMax;

        /// <summary>顶部目标血条 + 击杀进度。</summary>
        private RectTransform _targetRoot;
        private Text _targetName;
        private Text _targetHpText;
        private Image _targetFill;
        private Text _killLabel;

        /// <summary>右上返回按钮回调（由宿主接线到返回主城）。</summary>
        public System.Action ReturnClicked;

        // 左上小地图（原版战斗 HUD）：竞技场圆盘 + 玩家朝向 + 敌人红点
        private RectTransform _minimapRoot;
        private RectTransform _minimapArena;
        private RectTransform _minimapPlayer;
        private readonly List<Image> _minimapEnemies = new List<Image>();
        private Text _minimapTitle;
        private Text _minimapKill;
        private Vector3 _minimapCenter = Vector3.zero;
        private float _minimapWorldRadius = 23f;
        private const int MinimapEnemyMax = 8;
        private const float MinimapRadiusPx = 56f;

        private static Font _font;

        /// <summary>职业技能槽点击回调（P9-4.62）：参数为槽位 0~5；由宿主（GameUIFlow）接线到释放。</summary>
        public System.Action<int> ClassSkillClicked;

        /// <summary>普攻主槽点击回调（P9-4.66）：由宿主接线到 IssueAttackCommand。</summary>
        public System.Action AttackClicked;

        /// <summary>技能槽点击转发（IPointerClickHandler → 回调）。Slot=-1 表示普攻主槽。</summary>
        internal sealed class SkillSlotClicker : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
        {
            public int Slot;
            public XBattleFeedbackUI Owner;

            public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
            {
                if (Owner == null) return;
                if (Slot < 0) Owner.AttackClicked?.Invoke();
                else Owner.ClassSkillClicked?.Invoke(Slot);
            }
        }

        public int DamageTextCount => _damageTexts.Count;

        public int HpBarCount => _hpBars.Count;

        public bool SkillCooldownShown => _skillRoot != null && _skillRoot.gameObject.activeSelf;

        public bool IsCooldownReady => _skillRemaining <= 0f;

        /// <summary>职业技能槽冷却是否结束（P9-4.52）。</summary>
        public bool IsClassSkillReady(int slot)
        {
            return slot >= 0 && slot < _classRemaining.Length && _classRemaining[slot] <= 0f;
        }

        /// <summary>职业技能槽剩余冷却秒数（P9-4.52）。</summary>
        public float ClassSkillRemaining(int slot)
        {
            return slot >= 0 && slot < _classRemaining.Length ? _classRemaining[slot] : 0f;
        }

        public bool HasHitFeedback => _hitText != null && _hitText.gameObject.activeSelf;

        public bool IsPlayerFlashActive => _flash != null && _flash.gameObject.activeSelf;

        public bool LastDamageIsCritical { get; private set; }

        public string LastDamageText { get; private set; }

        /// <summary>当前显示的 Buff 图标数量（P9-4.12）。</summary>
        public int BuffIconCount => _buffIcons.Count;

        public string LastBuffLabel { get; private set; }

        /// <summary>创建一份独立的战斗反馈层。</summary>
        public static XBattleFeedbackUI Create()
        {
            var go = new GameObject("[BattleFeedbackUI]");
            return go.AddComponent<XBattleFeedbackUI>();
        }

        private void Awake()
        {
            var canvas = this.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            // P9-4.62：技能槽点击释放需要 GraphicRaycaster + 场景 EventSystem
            this.gameObject.AddComponent<UnityEngine.UI.GraphicRaycaster>();

            var rootGo = new GameObject("Root", typeof(RectTransform));
            _root = rootGo.GetComponent<RectTransform>();
            _root.SetParent(this.transform, false);
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;

            this.BuildSkillSlot();
            this.BuildClassSkillSlots();
            this.BuildHitFeedback();
            this.BuildBuffBar();
            this.BuildPlayerHud();
            this.BuildTargetHud();
            this.BuildMinimap();
        }

        // ============================================================
        //  伤害飘字
        // ============================================================

        public void ShowDamage(Vector3 worldPosition, float damage, bool critical)
        {
            string text = critical
                ? "暴击 " + Mathf.RoundToInt(damage)
                : Mathf.RoundToInt(damage).ToString();

            Color color = critical ? new Color(1f, 0.82f, 0.15f) : Color.white;
            Text label = this.NewText("Damage", critical ? 30 : 20, color);
            label.text = text;
            label.rectTransform.position = this.ToScreen(worldPosition + Vector3.up * 1.8f);
            // 原版风格：深色描边 + 投影，保证在亮地面/暗墙上都清晰
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = critical ? new Color(0.45f, 0.08f, 0f, 0.95f) : new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.6f, -1.6f);
            outline.useGraphicAlpha = true;

            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.55f);
            shadow.effectDistance = new Vector2(2.2f, -2.2f);
            shadow.useGraphicAlpha = true;

            // 暴击首帧就放大，随后由 UpdateDamageTexts 收到 1
            if (critical) label.rectTransform.localScale = Vector3.one * 1.45f;

            _damageTexts.Add(new DamageEntry
            {
                Rect = label.rectTransform,
                Text = label,
                Color = color,
                Elapsed = 0f,
                Life = this.DamageTextLifetime,
                Critical = critical,
            });

            this.LastDamageIsCritical = critical;
            this.LastDamageText = text;
        }

        // ============================================================
        //  世界血条
        // ============================================================

        public void SetEntityHp(int entityId, float hp, float maxHp, Vector3 worldPosition)
        {
            HpBarEntry entry;
            if (!_hpBars.TryGetValue(entityId, out entry))
            {
                entry = this.CreateHpBar();
                _hpBars[entityId] = entry;
            }

            entry.WorldPosition = worldPosition;
            entry.Hp = hp;
            entry.MaxHp = maxHp;
            entry.Fill.fillAmount = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
            entry.Root.position = this.ToScreen(worldPosition + Vector3.up * 2.2f);
        }

        public void RemoveEntity(int entityId)
        {
            HpBarEntry entry;
            if (!_hpBars.TryGetValue(entityId, out entry)) return;
            if (entry.Root != null) Destroy(entry.Root.gameObject);
            _hpBars.Remove(entityId);
        }

        // ============================================================
        //  受击提示 / 技能冷却
        // ============================================================

        public void ShowHitFeedback(string text, bool playerSide)
        {
            if (_hitText == null) return;

            _hitText.text = text ?? string.Empty;
            _hitText.gameObject.SetActive(true);
            _hitElapsed = 0f;

            if (playerSide && _flash != null)
            {
                _flash.gameObject.SetActive(true);
                _flashElapsed = 0f;
            }
        }

        /// <summary>设置技能图标颜色（无图标资源时的程序化占位；tint 供 CD 结束闪光恢复）。</summary>
        public void SetSkillIcon(Color color)
        {
            if (_skillIcon != null) _skillIcon.color = color;
            _skillTint = color;
        }

        /// <summary>普攻主槽真版图标（原版图集首格）：sprite 为空时保持程序化底色。</summary>
        public void SetAttackIcon(Sprite sprite, Color tint)
        {
            if (_skillIcon == null) return;
            if (sprite != null) _skillIcon.sprite = sprite;
            _skillIcon.color = tint;
            _skillTint = tint;
        }

        /// <summary>刷新技能冷却显示；就绪时不显示文字（露出完整图标，原版同款）。</summary>
        public void SetSkillCooldown(float remaining, float total)
        {
            _skillRemaining = remaining;
            _skillTotal = total;

            if (_skillRoot != null) _skillRoot.gameObject.SetActive(true);
            if (_skillText != null)
                _skillText.text = remaining > 0f ? remaining.ToString("0.0") + "s" : string.Empty;
            if (_skillFill != null)
                _skillFill.fillAmount = total > 0f ? Mathf.Clamp01(remaining / total) : 0f;

            // P9-4.67：主槽 CD 归零边沿 → 图标闪光
            if (_skillPrevRemaining > 0f && _skillRemaining <= 0f)
                _skillFlash = ClassFlashDuration;
            _skillPrevRemaining = _skillRemaining;
        }

        /// <summary>职业技能槽数量（S1：6）。</summary>
        public int ClassSlotCount => _classSkillRoots != null ? _classSkillRoots.Length : 0;

        /// <summary>槽位冷却文字（测试/调试用）。</summary>
        public string GetClassSlotLabel(int slot)
        {
            if (_classSkillTexts == null || slot < 0 || slot >= _classSkillTexts.Length || _classSkillTexts[slot] == null)
                return null;
            return _classSkillTexts[slot].text;
        }

        /// <summary>
        /// 刷新职业技能槽冷却（S1：slot 0~5 对应 PlayerClassSkills 六键），
        /// remaining&lt;=0 显示「就绪」；剩余时间由外部驱动，本方法只刷新显示。
        /// </summary>
        public void SetClassSkillCooldown(int slot, float remaining, float total)
        {
            if (slot < 0 || _classSkillRoots == null || slot >= _classSkillRoots.Length) return;
            _classRemaining[slot] = Mathf.Max(0f, remaining);
            _classTotal[slot] = Mathf.Max(0f, total);
            this.RefreshClassSlot(slot);
        }

        private void RefreshClassSlot(int i)
        {
            if (_classSkillRoots == null || _classSkillRoots[i] == null) return;
            _classSkillRoots[i].gameObject.SetActive(true);
            if (_classSkillTexts[i] != null)
                _classSkillTexts[i].text = _classRemaining[i] > 0f ? _classRemaining[i].ToString("0.0") : string.Empty;
            if (_classSkillFills[i] != null)
                _classSkillFills[i].fillAmount = _classTotal[i] > 0f ? Mathf.Clamp01(_classRemaining[i] / _classTotal[i]) : 0f;

            // P9-4.64：CD 期间图标压暗（45% 亮度），就绪恢复基色
            if (_classSkillIcons[i] != null && _classFlash[i] <= 0f)
            {
                Color c = _classSkillTints[i];
                _classSkillIcons[i].color = _classRemaining[i] > 0f
                    ? new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.45f, c.a) : c;
            }

            // P9-4.59：剩余冷却归零边沿 → 图标闪光
            if (_classPrevRemaining[i] > 0f && _classRemaining[i] <= 0f)
                _classFlash[i] = ClassFlashDuration;
            _classPrevRemaining[i] = _classRemaining[i];
        }

        private void UpdateClassSkillSlots()
        {
            // S1：纯显示——冷却剩余由外部（PlayerClassSkills）驱动，这里只做 CD 结束闪光衰减
            if (_classSkillRoots == null) return;
            for (int i = 0; i < _classSkillRoots.Length; i++)
            {
                if (_classFlash[i] > 0f)
                {
                    _classFlash[i] = Mathf.Max(0f, _classFlash[i] - Time.unscaledDeltaTime);
                    if (_classSkillIcons[i] != null)
                    {
                        float p = 1f - _classFlash[i] / ClassFlashDuration;
                        _classSkillIcons[i].color = Color.Lerp(Color.white, _classSkillTints[i], p);
                    }
                }
            }
        }

        /// <summary>
        /// 刷新 Buff 图标行（P9-4.12）：优先用原版 Buff 贴图（Buff_Data000001~），
        /// 圆形底 + 外圈（增益蓝 / 减益红）+ 右下叠层数；无贴图时回退文字占位。
        /// </summary>
        public void SetBuffs(IList<XBuffData> buffs, IList<int> stacks = null)
        {
            this.ClearBuffIcons();
            if (_buffRoot == null || buffs == null || buffs.Count == 0) return;

            for (int i = 0; i < buffs.Count; i++)
            {
                XBuffData data = buffs[i];
                if (data == null) continue;

                string label = string.IsNullOrEmpty(data.Icon) ? data.Name : data.Icon;
                if (string.IsNullOrEmpty(label)) label = "Buff";
                if (label.Length > 4) label = label.Substring(0, 4);

                int stack = stacks != null && i < stacks.Count ? stacks[i] : 1;

                var iconGo = new GameObject("Buff_" + data.Id, typeof(RectTransform), typeof(Image));
                RectTransform rect = iconGo.GetComponent<RectTransform>();
                rect.SetParent(_buffRoot, false);
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 0f);
                rect.pivot = new Vector2(0f, 0f);
                rect.sizeDelta = new Vector2(40f, 40f);
                rect.anchoredPosition = new Vector2(i * 44f, 0f);

                // 圆形外圈：增益蓝 / 减益红
                Image bg = iconGo.GetComponent<Image>();
                bg.sprite = CircleSprite;
                bg.color = data.IsDebuff
                    ? new Color(0.48f, 0.12f, 0.12f, 0.92f)
                    : new Color(0.10f, 0.20f, 0.34f, 0.92f);
                bg.raycastTarget = false;

                Sprite icon = this.LoadBuffIcon(data);
                if (icon != null)
                {
                    this.CreateImage(rect, "Icon", Color.white, 3f, icon);
                }
                else
                {
                    Text text = this.NewText("Label", 13, Color.white, rect);
                    text.rectTransform.anchorMin = Vector2.zero;
                    text.rectTransform.anchorMax = Vector2.one;
                    text.rectTransform.offsetMin = new Vector2(3f, 3f);
                    text.rectTransform.offsetMax = new Vector2(-3f, -3f);
                    text.text = stack > 1 ? label + stack : label;
                    text.alignment = TextAnchor.MiddleCenter;
                }

                if (stack > 1)
                {
                    Text stackText = this.NewText("Stack", 11, Color.white, rect);
                    stackText.rectTransform.anchorMin = new Vector2(1f, 0f);
                    stackText.rectTransform.anchorMax = new Vector2(1f, 0f);
                    stackText.rectTransform.pivot = new Vector2(1f, 0f);
                    stackText.rectTransform.sizeDelta = new Vector2(22f, 14f);
                    stackText.rectTransform.anchoredPosition = new Vector2(-2f, 1f);
                    stackText.alignment = TextAnchor.MiddleRight;
                    stackText.text = "x" + stack;
                    var outline = stackText.gameObject.AddComponent<Outline>();
                    outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
                    outline.effectDistance = new Vector2(1.2f, -1.2f);
                    outline.useGraphicAlpha = true;
                }

                _buffIcons.Add(iconGo);
                this.LastBuffLabel = stack > 1 ? label + stack : label;
            }
        }

        private static readonly Dictionary<string, Sprite> _buffIconSprites = new Dictionary<string, Sprite>();

        /// <summary>
        /// Buff 图标解析：配置里是贴图名（如 buff_01_gj）直接用；
        /// 中文名按语义映射到原版 Buff_Data 图标；最后按增益/减益兜底。
        /// </summary>
        private Sprite LoadBuffIcon(XBuffData data)
        {
            string key = ResolveBuffIconKey(data);
            if (string.IsNullOrEmpty(key)) return null;

            if (_buffIconSprites.TryGetValue(key, out var cached))
            {
                if (cached != null) return cached;
                _buffIconSprites.Remove(key);
            }

            Texture2D tex = OriginalResLoader.LoadTexture("textures_lib/" + key + ".png");
            Sprite sprite = tex != null ? CreateBuffSprite(tex) : null;
            _buffIconSprites[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// 原版 Buff 贴图多数是「纯黑底 + 亮色图标」且 alpha 全 255，
        /// 直接贴会盖住圆形底：这类图用最大通道亮度重建 alpha（黑底透明），
        /// 本身带透明通道的贴图（如 Buff_Data000004）保持原样。
        /// </summary>
        private static Sprite CreateBuffSprite(Texture2D tex)
        {
            var rect = new Rect(0f, 0f, tex.width, tex.height);
            var pivot = new Vector2(0.5f, 0.5f);

            if (HasAlphaChannel(tex))
                return Sprite.Create(tex, rect, pivot, 100f, 0, SpriteMeshType.FullRect);

            Color32[] src = tex.GetPixels32();
            Color32[] dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                Color32 c = src[i];
                int max = c.r > c.g ? c.r : c.g;
                if (c.b > max) max = c.b;
                c.a = (byte)max;
                dst[i] = c;
            }

            var keyed = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            keyed.name = tex.name + "_alpha";
            keyed.wrapMode = TextureWrapMode.Clamp;
            keyed.filterMode = tex.filterMode;
            keyed.SetPixels32(dst);
            keyed.Apply(false, false);

            return Sprite.Create(keyed, new Rect(0f, 0f, keyed.width, keyed.height), pivot, 100f, 0,
                                 SpriteMeshType.FullRect);
        }

        /// <summary>抽样四角 + 中心 alpha（Color.a 为 0~1），判断贴图是否自带透明通道。</summary>
        private static bool HasAlphaChannel(Texture2D tex)
        {
            if (tex.width < 2 || tex.height < 2) return true;
            return tex.GetPixel(0, 0).a < 0.999f
                || tex.GetPixel(tex.width - 1, tex.height - 1).a < 0.999f
                || tex.GetPixel(tex.width / 2, tex.height / 2).a < 0.999f;
        }

        private static string ResolveBuffIconKey(XBuffData data)
        {
            if (data == null) return null;

            // 真实表 Icon 列若直接是贴图名，优先用原图
            if (!string.IsNullOrEmpty(data.Icon) && File.Exists(BuffIconPath(data.Icon)))
                return data.Icon;

            string name = string.IsNullOrEmpty(data.Name) ? data.Icon : data.Name;
            if (!string.IsNullOrEmpty(name))
            {
                if (name.Contains("强化") || name.Contains("防御") || name.Contains("减伤")) return "Buff_Data000003";
                if (name.Contains("破甲") || name.Contains("破防") || name.Contains("击破")) return "Buff_Data000004";
                if (name.Contains("攻击") || name.Contains("增伤")) return "Buff_Data000006";
                if (name.Contains("加速") || name.Contains("冷却")) return "Buff_Data000002";
                if (name.Contains("回复") || name.Contains("治疗")) return "Buff_Data000001";
            }

            return data.IsDebuff ? "Buff_Data000004" : "Buff_Data000001";
        }

        private static string BuffIconPath(string key)
        {
            return Path.Combine(OriginalResLoader.Root, "textures_lib", key + ".png");
        }

        // ============================================================
        //  清理
        // ============================================================

        public void ClearAll()
        {
            for (int i = 0; i < _damageTexts.Count; i++)
                if (_damageTexts[i].Text != null) Destroy(_damageTexts[i].Text.gameObject);
            _damageTexts.Clear();

            foreach (var kv in _hpBars)
                if (kv.Value.Root != null) Destroy(kv.Value.Root.gameObject);
            _hpBars.Clear();

            if (_hitText != null) _hitText.gameObject.SetActive(false);
            if (_flash != null) _flash.gameObject.SetActive(false);
            if (_skillRoot != null) _skillRoot.gameObject.SetActive(false);

            if (_classSkillRoots != null)
            {
                for (int i = 0; i < _classSkillRoots.Length; i++)
                {
                    if (_classSkillRoots[i] != null) _classSkillRoots[i].gameObject.SetActive(false);
                    _classRemaining[i] = 0f;
                    _classTotal[i] = 0f;
                }
            }

            this.ClearBuffIcons();
            this.LastBuffLabel = null;
            // QTE 提示：副本清场时隐藏（对象随副本 UI 销毁，仅重置缓存文本）
            if (_qteHint != null) _qteHint.gameObject.SetActive(false);
            _qteHintText = null;
            // 大招黑幕：副本清场时一并隐藏
            if (_curtain != null) _curtain.gameObject.SetActive(false);
            _curtainElapsed = 0f;
            _curtainDuration = 0f;
        }

        private void ClearBuffIcons()
        {
            for (int i = 0; i < _buffIcons.Count; i++)
                if (_buffIcons[i] != null) Destroy(_buffIcons[i]);
            _buffIcons.Clear();
        }

        public void Dispose()
        {
            if (this.gameObject == null) return;
            // 编辑模式下 Destroy 无效（测试跑完会残留整套 HUD/红屏），直接 Immediate 销毁
            if (!Application.isPlaying)
            {
                DestroyImmediate(this.gameObject);
                return;
            }
            this.ClearAll();
            Destroy(this.gameObject);
        }

        // ============================================================
        //  每帧
        // ============================================================

        private void Update()
        {
            this.UpdateDamageTexts();
            this.UpdateHitFeedback();
            this.UpdateHpBars();
            this.UpdateMainSkillSlot();
            this.UpdateClassSkillSlots();
            this.UpdatePressFeedback();
            this.UpdateShakeFeedback();
            this.UpdateSkillLabel();
            this.UpdateSolidCurtain();
        }

        /// <summary>冷却被拒抖动（P9-4.71）：CD 中按下对应槽位左右摆动提示不可用。</summary>
        public void RejectSlot(int slot)
        {
            RectTransform t = slot < 0 ? _skillRoot : (_classSkillRoots != null && slot >= 0 && slot < _classSkillRoots.Length ? _classSkillRoots[slot] : null);
            if (t == null) return;
            _shakeTarget = t;
            _shakeBase = t.anchoredPosition;
            _shakeElapsed = ShakeDuration;
            ActiveShakeSlot = slot;
        }

        /// <summary>技能名浮现（P9-4.71）：释放成功时主槽上方展示技能名，0.8s 上飘淡出。</summary>
        public void ShowSkillLabel(string name)
        {
            if (string.IsNullOrEmpty(name) || _skillRoot == null) return;
            if (_skillLabel == null)
            {
                _skillLabel = this.NewText("SkillLabel", 22, new Color(1f, 0.92f, 0.6f));
                _skillLabel.rectTransform.sizeDelta = new Vector2(400f, 36f);
            }
            _skillLabel.text = name;
            // 底部技能条居中：标签抬到技能条上方，避免压住图标
            Transform anchor = _skillBarRoot != null ? _skillBarRoot : _skillRoot;
            Vector3 pos = anchor.position;
            _skillLabel.rectTransform.position = new Vector3(pos.x, pos.y + 96f, 0f);
            _skillLabel.gameObject.SetActive(true);
            _skillLabel.color = new Color(1f, 0.92f, 0.6f, 1f);
            _skillLabelElapsed = SkillLabelLifetime;
        }

        private void UpdateShakeFeedback()
        {
            if (_shakeElapsed <= 0f) return;
            _shakeElapsed = Mathf.Max(0f, _shakeElapsed - Time.unscaledDeltaTime);
            if (_shakeTarget == null) return;
            float amp = 6f * (_shakeElapsed / ShakeDuration);
            _shakeTarget.anchoredPosition = _shakeBase + new Vector2(Mathf.Sin(_shakeElapsed * 60f) * amp, 0f);
            if (_shakeElapsed <= 0f)
            {
                _shakeTarget.anchoredPosition = _shakeBase;
                ActiveShakeSlot = -2;
            }
        }

        private void UpdateSkillLabel()
        {
            if (_skillLabelElapsed <= 0f || _skillLabel == null) return;
            _skillLabelElapsed = Mathf.Max(0f, _skillLabelElapsed - Time.unscaledDeltaTime);
            _skillLabel.rectTransform.position += Vector3.up * (30f * Time.unscaledDeltaTime);
            float remain = _skillLabelElapsed;
            Color c = _skillLabel.color;
            c.a = remain < 0.3f ? remain / 0.3f : 1f;
            _skillLabel.color = c;
            if (remain <= 0f) _skillLabel.gameObject.SetActive(false);
        }

        /// <summary>
        /// QTE 接续提示（原版 QTE_Key）：受击/特殊状态窗口激活时常驻显示"QTE→技能名（按键 N）"，
        /// 传 null/空隐藏。文本未变化时不重建，避免每帧 SetActive 抖动。
        /// </summary>
        public void ShowQteHint(string text)
        {
            if (_qteHintText == text) return;
            _qteHintText = text;
            if (string.IsNullOrEmpty(text))
            {
                if (_qteHint != null) _qteHint.gameObject.SetActive(false);
                return;
            }
            if (_qteHint == null)
            {
                _qteHint = this.NewText("QteHint", 20, new Color(0.6f, 1f, 0.75f));
                _qteHint.rectTransform.sizeDelta = new Vector2(460f, 30f);
            }
            _qteHint.text = text;
            Transform anchor = _skillBarRoot != null ? _skillBarRoot : _skillRoot;
            if (anchor != null)
            {
                Vector3 pos = anchor.position;
                _qteHint.rectTransform.position = new Vector3(pos.x, pos.y + 132f, 0f);
            }
            _qteHint.gameObject.SetActive(true);
        }

        /// <summary>
        /// 大招黑幕（原版 SolidBlack/Solid_End）：全屏黑色遮罩淡入并持续 duration 秒后淡出。
        /// 遮罩置于本 Canvas 最上层、不拦截点击（raycastTarget=false）。
        /// </summary>
        public void ShowSolidCurtain(float duration)
        {
            if (duration <= 0f) return;
            if (_curtain == null)
            {
                var go = new GameObject("SolidCurtain", typeof(RectTransform), typeof(Image));
                RectTransform rect = go.GetComponent<RectTransform>();
                rect.SetParent(_root, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                _curtain = go.GetComponent<Image>();
                _curtain.color = new Color(0f, 0f, 0f, 0f);
                _curtain.raycastTarget = false;
                go.transform.SetAsLastSibling();
            }
            _curtain.gameObject.SetActive(true);
            _curtainDuration = Mathf.Max(CurtainFadeIn, duration);
            _curtainElapsed = 0f;
            this.SetCurtainAlpha(0f);
        }

        /// <summary>立即隐藏黑幕（副本清场/中断时调用）。</summary>
        public void HideSolidCurtain()
        {
            if (_curtain != null) _curtain.gameObject.SetActive(false);
            _curtainElapsed = 0f;
            _curtainDuration = 0f;
        }

        private void UpdateSolidCurtain()
        {
            if (_curtain == null || !_curtain.gameObject.activeSelf) return;
            _curtainElapsed += Time.unscaledDeltaTime;
            this.SetCurtainAlpha(CurtainAlphaAt(_curtainElapsed, _curtainDuration));
            if (_curtainElapsed >= _curtainDuration) _curtain.gameObject.SetActive(false);
        }

        private void SetCurtainAlpha(float alpha)
        {
            if (_curtain == null) return;
            Color c = _curtain.color;
            c.a = Mathf.Clamp01(alpha);
            _curtain.color = c;
        }

        /// <summary>按压反馈（P9-4.69）：释放成功时槽位瞬时缩到 0.85 再 0.15s 回弹到 1。</summary>
        public void PressSlot(int slot)
        {
            RectTransform t = slot < 0 ? _skillRoot : (_classSkillRoots != null && slot >= 0 && slot < _classSkillRoots.Length ? _classSkillRoots[slot] : null);
            if (t == null) return;
            _pressTarget = t;
            _pressElapsed = PressDuration;
            ActivePressSlot = slot;
            t.localScale = Vector3.one * 0.85f;
        }

        private void UpdatePressFeedback()
        {
            if (_pressElapsed <= 0f) return;
            _pressElapsed = Mathf.Max(0f, _pressElapsed - Time.unscaledDeltaTime);
            if (_pressTarget != null)
                _pressTarget.localScale = Vector3.one * (1f - _pressElapsed / PressDuration * 0.15f);
            if (_pressElapsed <= 0f)
            {
                if (_pressTarget != null) _pressTarget.localScale = Vector3.one;
                ActivePressSlot = -2;
            }
        }

        /// <summary>主槽 CD 结束闪光（P9-4.67）：与职业槽同款白→tint 渐变。</summary>
        private void UpdateMainSkillSlot()
        {
            if (_skillFlash <= 0f || _skillIcon == null) return;
            _skillFlash = Mathf.Max(0f, _skillFlash - Time.unscaledDeltaTime);
            float p = 1f - _skillFlash / ClassFlashDuration;
            _skillIcon.color = Color.Lerp(Color.white, _skillTint, p);
        }

        private void UpdateDamageTexts()
        {
            for (int i = _damageTexts.Count - 1; i >= 0; i--)
            {
                DamageEntry entry = _damageTexts[i];
                if (entry.Text == null)
                {
                    _damageTexts.RemoveAt(i);
                    continue;
                }

                entry.Elapsed += Time.unscaledDeltaTime;
                entry.Rect.position += Vector3.up * (40f * Time.unscaledDeltaTime);

                // 暴击出生弹一下：0.12s 内从 1.45 收到 1
                if (entry.Critical)
                {
                    float pop = Mathf.Clamp01(entry.Elapsed / 0.12f);
                    float scale = Mathf.Lerp(1.45f, 1f, pop);
                    entry.Rect.localScale = new Vector3(scale, scale, 1f);
                }

                float remain = Mathf.Clamp01(1f - entry.Elapsed / Mathf.Max(0.01f, entry.Life));
                Color c = entry.Color;
                c.a = remain;
                entry.Text.color = c;

                if (entry.Elapsed >= entry.Life)
                {
                    Destroy(entry.Text.gameObject);
                    _damageTexts.RemoveAt(i);
                }
            }
        }

        private void UpdateHitFeedback()
        {
            if (_hitText != null && _hitText.gameObject.activeSelf)
            {
                _hitElapsed += Time.unscaledDeltaTime;
                Color c = _hitText.color;
                c.a = Mathf.Clamp01(1f - _hitElapsed / Mathf.Max(0.01f, this.HitTextLifetime));
                _hitText.color = c;
                if (_hitElapsed >= this.HitTextLifetime) _hitText.gameObject.SetActive(false);
            }

            if (_flash != null && _flash.gameObject.activeSelf)
            {
                _flashElapsed += Time.unscaledDeltaTime;
                Color c = _flash.color;
                c.a = Mathf.Clamp01(0.12f * (1f - _flashElapsed / Mathf.Max(0.01f, this.HitTextLifetime)));
                _flash.color = c;
                if (_flashElapsed >= this.HitTextLifetime) _flash.gameObject.SetActive(false);
            }
        }

        private void UpdateHpBars()
        {
            if (_hpBars.Count == 0) return;
            foreach (var kv in _hpBars)
            {
                HpBarEntry entry = kv.Value;
                if (entry.Root == null) continue;
                entry.Root.position = this.ToScreen(entry.WorldPosition + Vector3.up * 2.2f);
            }
        }

        // ============================================================
        //  构建
        // ============================================================

        private void BuildHitFeedback()
        {
            _hitText = this.NewText("HitFeedback", 24, new Color(1f, 0.35f, 0.3f));
            _hitText.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            _hitText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _hitText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _hitText.rectTransform.anchoredPosition = new Vector2(0f, -80f);
            _hitText.rectTransform.sizeDelta = new Vector2(320f, 40f);
            _hitText.alignment = TextAnchor.MiddleCenter;
            var hitOutline = _hitText.gameObject.AddComponent<Outline>();
            hitOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            hitOutline.effectDistance = new Vector2(1.5f, -1.5f);
            hitOutline.useGraphicAlpha = true;
            _hitText.gameObject.SetActive(false);

            var flashGo = new GameObject("PlayerHitFlash", typeof(RectTransform), typeof(Image));
            RectTransform flashRect = flashGo.GetComponent<RectTransform>();
            flashRect.SetParent(_root, false);
            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.offsetMin = Vector2.zero;
            flashRect.offsetMax = Vector2.zero;

            _flash = flashGo.GetComponent<Image>();
            _flash.color = new Color(1f, 0f, 0f, 0.12f);
            _flash.raycastTarget = false;
            flashGo.SetActive(false);
        }

        private void BuildSkillSlot()
        {
            // 原版底部技能条：居中一排，普攻大槽在左，6 个职业技能槽横向接在右侧
            var barGo = new GameObject("SkillBar", typeof(RectTransform));
            _skillBarRoot = barGo.GetComponent<RectTransform>();
            _skillBarRoot.SetParent(_root, false);
            _skillBarRoot.anchorMin = new Vector2(0.5f, 0f);
            _skillBarRoot.anchorMax = new Vector2(0.5f, 0f);
            _skillBarRoot.pivot = new Vector2(0.5f, 0f);
            _skillBarRoot.anchoredPosition = new Vector2(0f, 20f);
            _skillBarRoot.sizeDelta = new Vector2(464f, 76f);

            var slotGo = new GameObject("SkillSlot", typeof(RectTransform));
            _skillRoot = slotGo.GetComponent<RectTransform>();
            _skillRoot.SetParent(_skillBarRoot, false);
            _skillRoot.anchorMin = Vector2.zero;
            _skillRoot.anchorMax = Vector2.zero;
            _skillRoot.pivot = Vector2.zero;
            _skillRoot.anchoredPosition = Vector2.zero;
            _skillRoot.sizeDelta = new Vector2(76f, 76f);

            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            RectTransform bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.SetParent(_skillRoot, false);
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            Image bg = bgGo.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.55f);
            // P9-4.66：主槽（普攻）也是虚拟按键——点击转发 AttackClicked
            bg.raycastTarget = true;
            var mainClicker = bgGo.AddComponent<SkillSlotClicker>();
            mainClicker.Slot = -1;
            mainClicker.Owner = this;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            RectTransform iconRect = iconGo.GetComponent<RectTransform>();
            iconRect.SetParent(_skillRoot, false);
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(6f, 6f);
            iconRect.offsetMax = new Vector2(-6f, -6f);
            _skillIcon = iconGo.GetComponent<Image>();
            _skillIcon.color = new Color(0.25f, 0.55f, 1f, 0.8f);
            _skillIcon.raycastTarget = false;

            var fillGo = new GameObject("Cooldown", typeof(RectTransform), typeof(Image));
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.SetParent(_skillRoot, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(6f, 6f);
            fillRect.offsetMax = new Vector2(-6f, -6f);
            _skillFill = fillGo.GetComponent<Image>();
            // P9-4.59：主槽同样走 radial 扇形遮罩
            _skillFill.type = Image.Type.Filled;
            _skillFill.fillMethod = Image.FillMethod.Radial360;
            _skillFill.fillOrigin = (int)Image.Origin360.Top;
            _skillFill.color = new Color(0f, 0f, 0f, 0.55f);
            _skillFill.raycastTarget = false;

            _skillText = this.NewText("CooldownText", 18, Color.white, _skillRoot);
            _skillText.rectTransform.anchorMin = Vector2.zero;
            _skillText.rectTransform.anchorMax = Vector2.one;
            _skillText.rectTransform.offsetMin = Vector2.zero;
            _skillText.rectTransform.offsetMax = Vector2.zero;
            _skillText.alignment = TextAnchor.MiddleCenter;
            _skillText.text = string.Empty;

            // 连招段位指示（P9-4.73）：主槽下缘 3 个小圆点，点亮已推进段数
            _comboDots = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var dotGo = new GameObject("ComboDot" + i, typeof(RectTransform), typeof(Image));
                RectTransform dotRect = dotGo.GetComponent<RectTransform>();
                dotRect.SetParent(_skillRoot, false);
                dotRect.anchorMin = new Vector2(0.5f, 0f);
                dotRect.anchorMax = new Vector2(0.5f, 0f);
                dotRect.pivot = new Vector2(0.5f, 0f);
                dotRect.sizeDelta = new Vector2(10f, 10f);
                dotRect.anchoredPosition = new Vector2((i - 1) * 16f, 4f);
                _comboDots[i] = dotGo.GetComponent<Image>();
                _comboDots[i].color = new Color(1f, 1f, 1f, 0.25f);
                _comboDots[i].raycastTarget = false;
            }

            _skillRoot.gameObject.SetActive(false);
        }

        /// <summary>连招段位（P9-4.73）：step 0~2 点亮对应点数，-1 全灭（空闲）。</summary>
        public void SetComboStep(int step)
        {
            ComboStep = step;
            if (_comboDots == null) return;
            for (int i = 0; i < 3; i++)
                _comboDots[i].color = i <= step
                    ? new Color(1f, 0.82f, 0.15f, 0.95f)
                    : new Color(1f, 1f, 1f, 0.25f);
        }

        /// <summary>职业技能 6 槽（S1）：底部技能条上一排横列，图标按槽位程序化配色。</summary>
        private void BuildClassSkillSlots()
        {
            const int count = 6;
            _classSkillRoots = new RectTransform[count];
            _classSkillFills = new Image[count];
            _classSkillIcons = new Image[count];
            _classSkillTexts = new Text[count];
            _classSkillKeyTexts = new Text[count];

            Color[] iconColors =
            {
                new Color(0.25f, 0.65f, 1f, 0.8f),
                new Color(1f, 0.6f, 0.2f, 0.8f),
                new Color(0.4f, 0.85f, 0.4f, 0.8f),
                new Color(0.75f, 0.45f, 1f, 0.8f),
                new Color(1f, 0.85f, 0.35f, 0.8f),
                new Color(0.35f, 0.9f, 0.9f, 0.8f),
            };

            for (int i = 0; i < count; i++)
            {
                var slotGo = new GameObject("ClassSkillSlot" + i, typeof(RectTransform));
                RectTransform root = slotGo.GetComponent<RectTransform>();
                root.SetParent(_skillBarRoot != null ? _skillBarRoot : _root, false);
                root.anchorMin = Vector2.zero;
                root.anchorMax = Vector2.zero;
                root.pivot = Vector2.zero;
                // 底部技能条：普攻大槽占 0~76，职业技能槽从 86 起每 64 一个横排
                root.anchoredPosition = new Vector2(86f + i * 64f, 9f);
                root.sizeDelta = new Vector2(58f, 58f);

                var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
                RectTransform bgRect = bgGo.GetComponent<RectTransform>();
                bgRect.SetParent(root, false);
                bgRect.anchorMin = Vector2.zero;
                bgRect.anchorMax = Vector2.one;
                bgRect.offsetMin = Vector2.zero;
                bgRect.offsetMax = Vector2.zero;
                Image bg = bgGo.GetComponent<Image>();
                bg.color = new Color(0f, 0f, 0f, 0.55f);
                // P9-4.62：槽底接收点击（转发 IPointerClickHandler → ClassSkillClicked）
                bg.raycastTarget = true;
                var clicker = bgGo.AddComponent<SkillSlotClicker>();
                clicker.Slot = i;
                clicker.Owner = this;

                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                RectTransform iconRect = iconGo.GetComponent<RectTransform>();
                iconRect.SetParent(root, false);
                iconRect.anchorMin = Vector2.zero;
                iconRect.anchorMax = Vector2.one;
                iconRect.offsetMin = new Vector2(4f, 4f);
                iconRect.offsetMax = new Vector2(-4f, -4f);
                Image icon = iconGo.GetComponent<Image>();
                icon.color = iconColors[i];
                // 无真版图标的槽位沿用程序化基色，避免刷新时被透明 tint 刷没
                _classSkillTints[i] = iconColors[i];
                icon.raycastTarget = false;

                var fillGo = new GameObject("Cooldown", typeof(RectTransform), typeof(Image));
                RectTransform fillRect = fillGo.GetComponent<RectTransform>();
                fillRect.SetParent(root, false);
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = new Vector2(4f, 4f);
                fillRect.offsetMax = new Vector2(-4f, -4f);
                Image fill = fillGo.GetComponent<Image>();
                // P9-4.59：radial 扇形冷却遮罩（fillAmount 此前无 Filled 类型，从未生效）
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Radial360;
                fill.fillOrigin = (int)Image.Origin360.Top;
                fill.color = new Color(0f, 0f, 0f, 0.6f);
                fill.raycastTarget = false;

                Text text = this.NewText("CooldownText", 20, Color.white, root);
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = Vector2.zero;
                text.rectTransform.offsetMax = Vector2.zero;
                text.alignment = TextAnchor.MiddleCenter;
                text.text = string.Empty;

                // P9-4.59：键位角标（左上角 1~6，对应键盘 Alpha1~6 直通）
                Text keyText = this.NewText("KeyLabel", 16, new Color(1f, 0.92f, 0.6f, 0.95f), root);
                keyText.rectTransform.anchorMin = new Vector2(0f, 1f);
                keyText.rectTransform.anchorMax = new Vector2(0f, 1f);
                keyText.rectTransform.pivot = new Vector2(0f, 1f);
                // NewText 默认 320×40 居中矩形：不定尺寸会让数字画到相邻槽/主槽上（图标遮挡）
                keyText.rectTransform.sizeDelta = new Vector2(20f, 20f);
                keyText.rectTransform.anchoredPosition = new Vector2(3f, -3f);
                keyText.alignment = TextAnchor.UpperLeft;
                keyText.text = (i + 1).ToString();

                _classSkillRoots[i] = root;
                _classSkillFills[i] = fill;
                _classSkillIcons[i] = icon;
                _classSkillTexts[i] = text;
                _classSkillKeyTexts[i] = keyText;
                root.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 设置职业技能槽真版图标（P9-4.55）：ClassSkillIconLibrary 切格产出，
        /// sprite 为空时保留程序化配色兜底；tint 总记录（CD 变暗/结束闪光恢复基色，P9-4.64）。
        /// </summary>
        public void SetClassSkillIcon(int slot, Sprite sprite, Color tint)
        {
            if (slot < 0 || _classSkillIcons == null || slot >= _classSkillIcons.Length) return;
            _classSkillTints[slot] = tint;
            if (sprite == null) return;
            _classSkillIcons[slot].sprite = sprite;
            _classSkillIcons[slot].color = tint;
        }

        private void BuildBuffBar()
        {
            var rootGo = new GameObject("BuffBar", typeof(RectTransform));
            _buffRoot = rootGo.GetComponent<RectTransform>();
            _buffRoot.SetParent(_root, false);
            _buffRoot.anchorMin = new Vector2(0f, 0f);
            _buffRoot.anchorMax = new Vector2(0f, 0f);
            _buffRoot.pivot = new Vector2(0f, 0f);
            // 抬高到 HP 球等级字（y=130~150）之上，避免叠字
            _buffRoot.anchoredPosition = new Vector2(30f, 205f);
            _buffRoot.sizeDelta = new Vector2(300f, 44f);
        }

        // ============================================================
        //  原版风格 HUD 构建
        // ============================================================

        /// <summary>
        /// 原版战斗 HUD：左下红色 HP 球、右下蓝色 MP 球（竖向液面填充），
        /// 等级/职业字贴在 HP 球上沿；不再使用横条。
        /// </summary>
        private void BuildPlayerHud()
        {
            // 全屏容器：两个球各占左右下角，整体显隐仍由 PlayerHud 控制
            var rootGo = new GameObject("PlayerHud", typeof(RectTransform));
            RectTransform root = rootGo.GetComponent<RectTransform>();
            root.SetParent(_root, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            const float orbSize = 110f;
            const float orbMargin = 24f;
            const float orbBottom = 22f;

            // HP 球（左）：职业色外圈由 SetPlayerClass 重新着色
            _hpFill = this.BuildHudOrb(root, "HpOrb", new Vector2(orbMargin, orbBottom),
                                       new Color(0.78f, 0.14f, 0.12f, 1f), out _hpLabel,
                                       out _portraitBg, new Color(0.55f, 0.16f, 0.16f, 0.95f));

            // MP 球（右）
            _mpFill = this.BuildHudOrb(root, "MpOrb", new Vector2(-orbMargin, orbBottom),
                                       new Color(0.15f, 0.42f, 0.92f, 1f), out _mpLabel,
                                       out _, new Color(0.18f, 0.30f, 0.55f, 0.95f),
                                       anchorRight: true);

            // 等级（HP 球上沿居中）
            _levelText = this.NewText("LevelText", 14, new Color(1f, 0.87f, 0.55f), root);
            _levelText.rectTransform.anchorMin = Vector2.zero;
            _levelText.rectTransform.anchorMax = Vector2.zero;
            _levelText.rectTransform.pivot = Vector2.zero;
            _levelText.rectTransform.sizeDelta = new Vector2(orbSize, 20f);
            _levelText.rectTransform.anchoredPosition = new Vector2(orbMargin, orbBottom + orbSize - 2f);
            _levelText.alignment = TextAnchor.MiddleCenter;
            _levelText.text = "Lv.1";

            // 职业首字（HP 球内上沿水印）
            _portraitText = this.NewText("ClassLabel", 16, new Color(1f, 1f, 1f, 0.85f), root);
            _portraitText.rectTransform.anchorMin = Vector2.zero;
            _portraitText.rectTransform.anchorMax = Vector2.zero;
            _portraitText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _portraitText.rectTransform.sizeDelta = new Vector2(24f, 24f);
            _portraitText.rectTransform.anchoredPosition = new Vector2(orbMargin + orbSize * 0.5f, orbBottom + orbSize - 30f);
            _portraitText.text = "战";
        }

        /// <summary>圆形血/蓝球：职业色外圈 + 暗底 + 竖向液面填充 + 居中数值。</summary>
        private Image BuildHudOrb(RectTransform parent, string name, Vector2 pos, Color fillColor,
                                  out Text value, out Image ring, Color ringColor, bool anchorRight = false)
        {
            var orbGo = new GameObject(name, typeof(RectTransform));
            RectTransform orb = orbGo.GetComponent<RectTransform>();
            orb.SetParent(parent, false);
            Vector2 anchor = new Vector2(anchorRight ? 1f : 0f, 0f);
            orb.anchorMin = anchor;
            orb.anchorMax = anchor;
            orb.pivot = anchor;
            orb.anchoredPosition = pos;
            orb.sizeDelta = new Vector2(110f, 110f);

            Sprite circle = CircleSprite;
            ring = this.CreateImage(orb, "Ring", ringColor, 0f, circle);
            this.CreateImage(orb, "Back", new Color(0.04f, 0.05f, 0.07f, 0.95f), 4f, circle);

            Image fill = this.CreateImage(orb, "Fill", fillColor, 9f, circle);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Vertical;
            fill.fillOrigin = (int)Image.OriginVertical.Bottom;
            fill.fillAmount = 1f;

            value = this.NewText(name + "Text", 13, Color.white, orb);
            value.rectTransform.anchorMin = Vector2.zero;
            value.rectTransform.anchorMax = Vector2.one;
            value.rectTransform.offsetMin = new Vector2(4f, 0f);
            value.rectTransform.offsetMax = new Vector2(-4f, 0f);
            value.alignment = TextAnchor.MiddleCenter;
            value.text = "0/0";
            return fill;
        }

        /// <summary>顶部目标条：怪物名 + HP 条 + 击杀进度；右上角返回按钮。</summary>
        private void BuildTargetHud()
        {
            var rootGo = new GameObject("TargetHud", typeof(RectTransform));
            _targetRoot = rootGo.GetComponent<RectTransform>();
            _targetRoot.SetParent(_root, false);
            _targetRoot.anchorMin = new Vector2(0.5f, 1f);
            _targetRoot.anchorMax = new Vector2(0.5f, 1f);
            _targetRoot.pivot = new Vector2(0.5f, 1f);
            _targetRoot.anchoredPosition = new Vector2(0f, -22f);
            _targetRoot.sizeDelta = new Vector2(460f, 74f);

            _targetName = this.NewText("TargetName", 18, new Color(1f, 0.95f, 0.85f), _targetRoot);
            _targetName.rectTransform.anchorMin = new Vector2(0f, 1f);
            _targetName.rectTransform.anchorMax = new Vector2(1f, 1f);
            _targetName.rectTransform.pivot = new Vector2(0.5f, 1f);
            _targetName.rectTransform.sizeDelta = new Vector2(460f, 26f);
            _targetName.rectTransform.anchoredPosition = new Vector2(0f, 0f);
            _targetName.text = "目标";

            var barGo = new GameObject("TargetHp", typeof(RectTransform), typeof(Image));
            RectTransform barRect = barGo.GetComponent<RectTransform>();
            barRect.SetParent(_targetRoot, false);
            barRect.anchorMin = new Vector2(0.5f, 1f);
            barRect.anchorMax = new Vector2(0.5f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = new Vector2(0f, -30f);
            barRect.sizeDelta = new Vector2(340f, 16f);
            Image barBg = barGo.GetComponent<Image>();
            barBg.color = new Color(0f, 0f, 0f, 0.65f);
            barBg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.SetParent(barRect, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            _targetFill = fillGo.GetComponent<Image>();
            _targetFill.color = new Color(0.82f, 0.16f, 0.13f, 1f);
            _targetFill.type = Image.Type.Filled;
            _targetFill.fillMethod = Image.FillMethod.Horizontal;
            _targetFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _targetFill.fillAmount = 1f;
            _targetFill.raycastTarget = false;

            _targetHpText = this.NewText("TargetHpText", 12, Color.white, barRect);
            _targetHpText.rectTransform.anchorMin = Vector2.zero;
            _targetHpText.rectTransform.anchorMax = Vector2.one;
            _targetHpText.rectTransform.offsetMin = new Vector2(6f, 0f);
            _targetHpText.rectTransform.offsetMax = new Vector2(-6f, 0f);
            _targetHpText.alignment = TextAnchor.MiddleRight;
            _targetHpText.text = "0/0";

            _killLabel = this.NewText("KillProgress", 14, new Color(1f, 0.87f, 0.55f), _targetRoot);
            _killLabel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            _killLabel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _killLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
            _killLabel.rectTransform.anchoredPosition = new Vector2(0f, -50f);
            _killLabel.rectTransform.sizeDelta = new Vector2(220f, 18f);
            _killLabel.alignment = TextAnchor.MiddleCenter;
            _killLabel.text = "击杀 0/0";

            this.BuildReturnButton();
        }

        /// <summary>右上角返回主城按钮（战斗中原版 HUD 不显示中央面板）。</summary>
        private void BuildReturnButton()
        {
            var go = new GameObject("ReturnButton", typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(_root, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-20f, -16f);
            rect.sizeDelta = new Vector2(104f, 34f);

            Image bg = go.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.07f, 0.09f, 0.85f);

            var button = go.GetComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(() => { if (this.ReturnClicked != null) this.ReturnClicked(); });

            Text label = this.NewText("Label", 15, new Color(0.95f, 0.93f, 0.85f), rect);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
            label.text = "返回主城";
        }

        /// <summary>左上小地图 + 任务追踪（原版战斗 HUD）：竞技场圆盘、玩家朝向箭头、敌人红点。</summary>
        private void BuildMinimap()
        {
            var rootGo = new GameObject("Minimap", typeof(RectTransform));
            RectTransform root = rootGo.GetComponent<RectTransform>();
            root.SetParent(_root, false);
            root.anchorMin = new Vector2(0f, 1f);
            root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.anchoredPosition = new Vector2(20f, -18f);
            root.sizeDelta = new Vector2(156f, 156f);
            _minimapRoot = root;

            this.CreateImage(root, "Bg", new Color(0.03f, 0.04f, 0.06f, 0.72f), 0f);

            // 竞技场圆盘（贴图中心 = 世界坐标竞技场中心）
            var arenaGo = new GameObject("Arena", typeof(RectTransform), typeof(Image));
            RectTransform arena = arenaGo.GetComponent<RectTransform>();
            arena.SetParent(root, false);
            arena.anchorMin = Vector2.zero;
            arena.anchorMax = Vector2.one;
            arena.offsetMin = new Vector2(16f, 16f);
            arena.offsetMax = new Vector2(-16f, -16f);
            Image arenaImg = arenaGo.GetComponent<Image>();
            arenaImg.sprite = CircleSprite;
            arenaImg.color = new Color(0.30f, 0.33f, 0.38f, 0.9f);
            arenaImg.raycastTarget = false;
            _minimapArena = arena;
            this.CreateImage(arena, "Inner", new Color(0.08f, 0.09f, 0.12f, 0.95f), 3f, CircleSprite);

            // 玩家朝向箭头
            var playerGo = new GameObject("PlayerMark", typeof(RectTransform), typeof(Image));
            RectTransform player = playerGo.GetComponent<RectTransform>();
            player.SetParent(arena, false);
            player.anchorMin = new Vector2(0.5f, 0.5f);
            player.anchorMax = new Vector2(0.5f, 0.5f);
            player.pivot = new Vector2(0.5f, 0.5f);
            player.sizeDelta = new Vector2(16f, 16f);
            Image playerImg = playerGo.GetComponent<Image>();
            playerImg.sprite = ArrowSprite;
            playerImg.color = new Color(1f, 0.9f, 0.35f, 1f);
            playerImg.raycastTarget = false;
            _minimapPlayer = player;

            // 敌人红点池
            for (int i = 0; i < MinimapEnemyMax; i++)
            {
                var dotGo = new GameObject("EnemyMark" + i, typeof(RectTransform), typeof(Image));
                RectTransform dot = dotGo.GetComponent<RectTransform>();
                dot.SetParent(arena, false);
                dot.anchorMin = new Vector2(0.5f, 0.5f);
                dot.anchorMax = new Vector2(0.5f, 0.5f);
                dot.pivot = new Vector2(0.5f, 0.5f);
                dot.sizeDelta = new Vector2(9f, 9f);
                Image dotImg = dotGo.GetComponent<Image>();
                dotImg.sprite = CircleSprite;
                dotImg.color = new Color(0.95f, 0.25f, 0.2f, 1f);
                dotImg.raycastTarget = false;
                dotGo.SetActive(false);
                _minimapEnemies.Add(dotImg);
            }

            // 北向标记
            Text north = this.NewText("North", 11, new Color(1f, 1f, 1f, 0.6f), root);
            north.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            north.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            north.rectTransform.pivot = new Vector2(0.5f, 1f);
            north.rectTransform.sizeDelta = new Vector2(20f, 16f);
            north.rectTransform.anchoredPosition = new Vector2(0f, -1f);
            north.text = "N";

            // 任务追踪（小地图下方）
            _minimapTitle = this.NewText("QuestTitle", 14, new Color(1f, 0.9f, 0.6f), _root);
            _minimapTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            _minimapTitle.rectTransform.anchorMax = new Vector2(0f, 1f);
            _minimapTitle.rectTransform.pivot = new Vector2(0f, 1f);
            _minimapTitle.rectTransform.sizeDelta = new Vector2(260f, 20f);
            _minimapTitle.rectTransform.anchoredPosition = new Vector2(20f, -180f);
            _minimapTitle.alignment = TextAnchor.UpperLeft;
            _minimapTitle.text = "副本";

            _minimapKill = this.NewText("QuestKill", 13, new Color(1f, 1f, 1f, 0.9f), _root);
            _minimapKill.rectTransform.anchorMin = new Vector2(0f, 1f);
            _minimapKill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _minimapKill.rectTransform.pivot = new Vector2(0f, 1f);
            _minimapKill.rectTransform.sizeDelta = new Vector2(260f, 20f);
            _minimapKill.rectTransform.anchoredPosition = new Vector2(20f, -200f);
            _minimapKill.alignment = TextAnchor.UpperLeft;
            _minimapKill.text = "击杀 0/0";
        }

        /// <summary>小地图配置（标题 + 竞技场中心/半径，世界坐标）；战斗开始时调用一次。</summary>
        public void ConfigureMinimap(string title, Vector3 center, float worldRadius)
        {
            if (!string.IsNullOrEmpty(title) && _minimapTitle != null) _minimapTitle.text = title;
            _minimapCenter = center;
            _minimapWorldRadius = worldRadius > 1f ? worldRadius : 23f;
        }

        /// <summary>刷新小地图：玩家位置/朝向 + 存活敌人位置（每帧，数量上限 8）。</summary>
        public void SetMinimap(Vector3 playerPos, Vector3 playerForward, IList<Vector3> enemies)
        {
            if (_minimapPlayer != null)
            {
                _minimapPlayer.anchoredPosition = WorldToMinimap(playerPos);
                float yaw = Mathf.Atan2(playerForward.x, playerForward.z) * Mathf.Rad2Deg;
                _minimapPlayer.localRotation = Quaternion.Euler(0f, 0f, -yaw);
            }

            int count = enemies != null ? enemies.Count : 0;
            for (int i = 0; i < _minimapEnemies.Count; i++)
            {
                Image dot = _minimapEnemies[i];
                if (dot == null) continue;
                bool show = i < count;
                if (dot.gameObject.activeSelf != show) dot.gameObject.SetActive(show);
                if (show) dot.rectTransform.anchoredPosition = WorldToMinimap(enemies[i]);
            }
        }

        /// <summary>世界坐标 → 小地图局部像素（超出竞技场半径时贴边）。</summary>
        private Vector2 WorldToMinimap(Vector3 world)
        {
            float dx = (world.x - _minimapCenter.x) / _minimapWorldRadius;
            float dz = (world.z - _minimapCenter.z) / _minimapWorldRadius;
            Vector2 p = new Vector2(dx, dz) * MinimapRadiusPx;
            float max = MinimapRadiusPx;
            if (p.sqrMagnitude > max * max) p = p.normalized * max;
            return p;
        }

        /// <summary>玩家状态刷新（HP/MP/等级/职业）。</summary>
        public void SetPlayerStatus(float hp, float maxHp, float mp, float maxMp, int level)
        {
            _hpCur = hp;
            _hpMax = maxHp;
            _mpCur = mp;
            _mpMax = maxMp;
            if (_hpFill != null) _hpFill.fillAmount = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
            if (_mpFill != null) _mpFill.fillAmount = maxMp > 0f ? Mathf.Clamp01(mp / maxMp) : 0f;
            if (_hpLabel != null) _hpLabel.text = Mathf.CeilToInt(hp) + "/" + Mathf.CeilToInt(maxHp);
            if (_mpLabel != null) _mpLabel.text = Mathf.CeilToInt(mp) + "/" + Mathf.CeilToInt(maxMp);
            if (_levelText != null) _levelText.text = "Lv." + level;
        }

        /// <summary>职业头像（0=战士 1=弓箭手 2=魔法师 3=牧师 4=学者）。</summary>
        public void SetPlayerClass(int classIndex)
        {
            string[] labels = { "战", "弓", "法", "牧", "学" };
            Color[] colors =
            {
                new Color(0.55f, 0.16f, 0.16f, 0.95f),
                new Color(0.16f, 0.45f, 0.22f, 0.95f),
                new Color(0.18f, 0.32f, 0.62f, 0.95f),
                new Color(0.55f, 0.48f, 0.16f, 0.95f),
                new Color(0.42f, 0.20f, 0.50f, 0.95f),
            };
            int i = Mathf.Clamp(classIndex, 0, labels.Length - 1);
            if (_portraitBg != null) _portraitBg.color = colors[i];
            if (_portraitText != null) _portraitText.text = labels[i];
        }

        /// <summary>当前目标（怪物名 + 血量）。</summary>
        public void SetTargetInfo(string name, float hp, float maxHp)
        {
            if (_targetName != null) _targetName.text = string.IsNullOrEmpty(name) ? "目标" : name;
            if (_targetFill != null) _targetFill.fillAmount = maxHp > 0f ? Mathf.Clamp01(hp / maxHp) : 0f;
            if (_targetHpText != null) _targetHpText.text = Mathf.CeilToInt(hp) + "/" + Mathf.CeilToInt(maxHp);
        }

        /// <summary>击杀进度（副本目标）。</summary>
        public void SetKillProgress(int kills, int target)
        {
            if (_killLabel != null) _killLabel.text = "击杀 " + kills + "/" + target;
            if (_minimapKill != null) _minimapKill.text = "击杀 " + kills + "/" + target;
        }

        /// <summary>S6 副本流转进度（小地图标题位）：如“前厅 · 第 2 波”。</summary>
        public void SetStageLabel(string text)
        {
            if (_minimapTitle != null) _minimapTitle.text = string.IsNullOrEmpty(text) ? "" : text;
        }

        /// <summary>战斗 HUD 显隐（非战斗/结算时可整体关掉）。</summary>
        public void SetHudVisible(bool visible)
        {
            if (_targetRoot != null) _targetRoot.gameObject.SetActive(visible);
            Transform hud = _root != null ? _root.Find("PlayerHud") : null;
            if (hud != null) hud.gameObject.SetActive(visible);
            Transform ret = _root != null ? _root.Find("ReturnButton") : null;
            if (ret != null) ret.gameObject.SetActive(visible);
            if (_minimapRoot != null) _minimapRoot.gameObject.SetActive(visible);
            if (_minimapTitle != null) _minimapTitle.gameObject.SetActive(visible);
            if (_minimapKill != null) _minimapKill.gameObject.SetActive(visible);
        }

        private HpBarEntry CreateHpBar()
        {
            var rootGo = new GameObject("HpBar", typeof(RectTransform));
            RectTransform rect = rootGo.GetComponent<RectTransform>();
            rect.SetParent(_root, false);
            rect.sizeDelta = new Vector2(88f, 10f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            RectTransform bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.SetParent(rect, false);
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            Image bg = bgGo.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.65f);
            bg.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.SetParent(rect, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(1f, 1f);
            fillRect.offsetMax = new Vector2(-1f, -1f);
            Image fill = fillGo.GetComponent<Image>();
            fill.color = new Color(0.9f, 0.2f, 0.15f, 0.95f);
            fill.raycastTarget = false;

            return new HpBarEntry { Root = rect, Fill = fill };
        }

        /// <summary>程序化圆形贴图（血/蓝球用，无美术资源依赖；跨 Play 销毁后自动重建）。</summary>
        private static Sprite _circleSprite;

        private static Sprite CircleSprite
        {
            get
            {
                if (_circleSprite != null) return _circleSprite;

                const int size = 128;
                float radius = size * 0.5f - 1f;
                float center = (size - 1) * 0.5f;
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - center;
                        float dy = y - center;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        byte a = (byte)(Mathf.Clamp01(radius - d + 1f) * 255f);
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.name = "HudCircle";
                _circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                                              100f, 0, SpriteMeshType.FullRect);
                return _circleSprite;
            }
        }

        /// <summary>小地图玩家朝向箭头（程序化三角形，尖朝上；跨 Play 销毁后自动重建）。</summary>
        private static Sprite _arrowSprite;

        private static Sprite ArrowSprite
        {
            get
            {
                if (_arrowSprite != null) return _arrowSprite;

                const int size = 32;
                float half = (size - 1) * 0.5f;
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    float ny = (y - half) / half;                     // -1 底 → 1 尖
                    float halfWidth = Mathf.Lerp(0.8f, 0f, (ny + 1f) * 0.5f);
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - half) / half;
                        byte a = Mathf.Abs(nx) <= halfWidth ? (byte)255 : (byte)0;
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.name = "HudArrow";
                _arrowSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                                             100f, 0, SpriteMeshType.FullRect);
                return _arrowSprite;
            }
        }

        /// <summary>在 parent 下建一个拉伸填充的 Image（圆形球体的外圈/暗底）。</summary>
        private Image CreateImage(RectTransform parent, string name, Color color, float inset, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);

            Image image = go.GetComponent<Image>();
            if (sprite != null) image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Text NewText(string name, int size, Color color, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent != null ? parent : _root, false);
            rect.sizeDelta = new Vector2(320f, 40f);

            var text = go.GetComponent<Text>();
            text.font = GetFont();
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private Vector3 ToScreen(Vector3 world)
        {
            Camera cam = Camera.main;
            if (cam != null) return cam.WorldToScreenPoint(world);
            return new Vector3(Screen.width * 0.5f, Screen.height * 0.6f, 0f);
        }

        private static Font GetFont()
        {
            if (_font != null) return _font;
            _font = Font.CreateDynamicFontFromOSFont("Arial", 18);
            if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 18);
            return _font;
        }
    }
}
