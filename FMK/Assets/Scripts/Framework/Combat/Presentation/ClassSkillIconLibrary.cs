using System.Collections.Generic;
using UnityEngine;
using NewFramework.OriginalRes;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// 职业技能槽真版图标库（P9-4.55）。
    ///
    /// 源（textures_lib，P9-4.52 登记的遗留项）：
    ///   SkillIcon_&lt;职业&gt;.png    彩色技能图集（512²，Warrior/Archer 有；Soceress/Cleric/Academic 仅剪影版）
    ///   SkillIcon_&lt;职业&gt;_A.png   alpha 剪影图集（512²，5 职业全有；RGB 全黑、图标内容在 alpha 通道）
    ///
    /// 限制：XSkillData XML 无图标字段；skilllist 表 icon 列只存图集整贴引用
    /// （SkillIcon/SkillIcon，运行时按 skillId 计算 UV，该映射不可还原）。
    /// 因此按 10×8 网格扫描剪影图，行优先取前 7 个非空格：
    /// 第 1 格给普攻主槽（图集首格为挥砍造型），后 6 格给职业技能槽——
    /// 视觉为真版资源，但与具体技能名不一一对应。
    /// </summary>
    public static class ClassSkillIconLibrary
    {
        /// <summary>职业 Tag（1~5）→ 图集文件名后缀（与 skillpackage 目录命名一致，Soceress 为原版拼写）。</summary>
        private static readonly string[] ClassTextureNames = { "Warrior", "Archer", "Soceress", "Cleric", "Academic" };

        /// <summary>剪影兜底染色（彩色图集缺失时按职业着色）。</summary>
        private static readonly Color[] ClassTints =
        {
            new Color(0.35f, 0.65f, 1f),   // warrior 蓝
            new Color(1f, 0.72f, 0.30f),   // archer 橙金
            new Color(0.62f, 0.50f, 1f),   // sorceress 紫蓝
            new Color(1f, 0.85f, 0.45f),   // cleric 金
            new Color(0.40f, 0.90f, 0.90f), // academic 青
        };

        private const int Columns = 10;
        private const int Rows = 8;
        private const int IconsPerClass = 6;

        /// <summary>每职业切出的图标总数：1 个普攻 + 6 个技能槽。</summary>
        private const int SpritesPerClass = IconsPerClass + 1;

        /// <summary>格内 alpha&gt;100 的像素数下限（排除毛边/半透明空格）。</summary>
        private const int MinOpaquePixels = 30;

        private static readonly Dictionary<int, Sprite[]> _cache = new Dictionary<int, Sprite[]>();
        private static readonly HashSet<int> _colored = new HashSet<int>();

        /// <summary>进入 Play 时清空：上一次运行创建的 Sprite/Texture 已随退出 Play 销毁。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            ResetCache();
        }

        /// <summary>清空图标缓存（换职业/资源重载时调用）。</summary>
        public static void ResetCache()
        {
            _cache.Clear();
            _colored.Clear();
        }

        /// <summary>
        /// 加载职业 6 个技能槽图标（跳过首格普攻图标）。贴图缺失或无可识别格返回 null，
        /// 上层保持 P9-4.52 的程序化配色兜底。
        /// </summary>
        public static Sprite[] Load(int classTag)
        {
            Sprite[] all = LoadAll(classTag);
            if (all == null || all.Length <= 1) return null;

            int count = Mathf.Min(IconsPerClass, all.Length - 1);
            var skillIcons = new Sprite[count];
            System.Array.Copy(all, 1, skillIcons, 0, count);
            return skillIcons;
        }

        /// <summary>普攻主槽图标：图集首格（挥砍造型），与 6 个技能槽图标不重复。</summary>
        public static Sprite LoadAttackIcon(int classTag)
        {
            Sprite[] all = LoadAll(classTag);
            return all != null && all.Length > 0 ? all[0] : null;
        }

        /// <summary>
        /// 按职业切出全部图标（首格 = 普攻，其后 = 技能槽），结果缓存。
        /// 贴图缺失或无可识别格返回 null。
        /// </summary>
        private static Sprite[] LoadAll(int classTag)
        {
            if (classTag < 1 || classTag > ClassTextureNames.Length) return null;
            if (_cache.TryGetValue(classTag, out var cached))
            {
                if (cached == null) return null;
                // 缓存里是上一次 Play 的 Sprite（已销毁）时重建
                if (cached.Length == 0 || cached[0] != null) return cached;
                _cache.Remove(classTag);
            }

            Sprite[] result = null;
            Texture2D alphaTex = OriginalResLoader.LoadTexture(AlphaPath(classTag));
            if (alphaTex != null) result = SliceIcons(classTag, alphaTex);

            _cache[classTag] = result;
            return result;
        }

        /// <summary>图标染色（彩色图集返回白；剪影图集返回职业色）。Load 失败时返回职业色。</summary>
        public static Color GetTint(int classTag)
        {
            if (classTag < 1 || classTag > ClassTextureNames.Length) return Color.white;
            return _colored.Contains(classTag) ? Color.white : ClassTints[classTag - 1];
        }

        private static string ColorPath(int classTag)
        {
            return "textures_lib/SkillIcon_" + ClassTextureNames[classTag - 1] + ".png";
        }

        private static string AlphaPath(int classTag)
        {
            return "textures_lib/SkillIcon_" + ClassTextureNames[classTag - 1] + "_A.png";
        }

        private static Sprite[] SliceIcons(int classTag, Texture2D alphaTex)
        {
            int w = alphaTex.width;
            int h = alphaTex.height;
            int cellW = w / Columns;
            int cellH = h / Rows;
            if (cellW <= 0 || cellH <= 0) return null;

            Color32[] pixels = alphaTex.GetPixels32();

            // 行优先（自顶向下，与图集视觉顺序一致）扫描非空格：首格普攻 + 6 技能槽
            var rects = new List<Rect>(SpritesPerClass);
            for (int row = Rows - 1; row >= 0 && rects.Count < SpritesPerClass; row--)
            {
                for (int col = 0; col < Columns && rects.Count < SpritesPerClass; col++)
                {
                    int count = 0;
                    int x0 = col * cellW;
                    int y0 = row * cellH;
                    for (int y = 0; y < cellH && count < MinOpaquePixels; y++)
                    {
                        int baseIdx = y0 * w + x0;
                        for (int x = 0; x < cellW; x++)
                            if (pixels[baseIdx + y * w + x].a > 100) count++;
                    }
                    if (count < MinOpaquePixels) continue;
                    rects.Add(new Rect(x0, y0, cellW, cellH));
                }
            }

            if (rects.Count == 0) return null;

            // 彩色图集存在 → 直接切真彩格；否则白化剪影 alpha（RGB 黑会乘黑，必须重建白色通道）。
            Texture2D colorTex = OriginalResLoader.LoadTexture(ColorPath(classTag));
            bool colored = colorTex != null;
            if (colored) _colored.Add(classTag);

            Texture2D sourceTex = colored ? colorTex : BuildWhiteAlpha(alphaTex);
            if (sourceTex == null) return null;

            var sprites = new Sprite[rects.Count];
            for (int i = 0; i < rects.Count; i++)
                sprites[i] = Sprite.Create(sourceTex, rects[i], new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);

            return sprites;
        }

        /// <summary>把剪影图 alpha 通道重建为白色 RGBA 贴图（不动 Loader 缓存的原贴图）。</summary>
        private static Texture2D BuildWhiteAlpha(Texture2D alphaTex)
        {
            Color32[] src = alphaTex.GetPixels32();
            var dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
                dst[i] = new Color32(255, 255, 255, src[i].a);

            var tex = new Texture2D(alphaTex.width, alphaTex.height, TextureFormat.RGBA32, false);
            tex.SetPixels32(dst);
            tex.Apply(false, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = alphaTex.name + "_white";
            return tex;
        }
    }
}
