using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using UnityEngine;
using NewFramework.CameraSystem;
using NewFramework.Combat;
using NewFramework.Combat.Presentation;
using NewFramework.Content;
using NewFramework.Core;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P9-4.42 XSkillData 解析器：读原版 skillpackage 技能脚本（textassets/skillpackage/**.txt）。
    /// 原版 XML 结构：ClipName 动画 / Result 命中判定帧 / Hit 受击表现 / Fx 特效触发 /
    /// Audio 音效 / Ja 连招接续 / Logical 逻辑窗口 / 冷却与施法距离。
    /// 调用：SkillDataLoader.Load("monster_koboldwarrior_attack")。
    /// </summary>
    public static class SkillDataLoader
    {
        /// <summary>XSkillData 扁平化解析结果（仅玩法需要的字段）。</summary>
        public sealed class XSkillData
        {
            public string name;          // <Name>
            public string clipName;      // <ClipName> 原文（Animation/<rig>/<clip>）
            public string clip;          // ClipName 末段 → 与 oanim 动画库名对应
            public float time;           // <Time> 技能总时长
            public float coolDown;       // <CoolDown>
            public float castRangeUpper; // <Cast_Range_Upper>
            public float castScope;      // <Cast_Scope>

            // S1：逻辑与类型（对齐原版 TypeToken / XLogicalData）
            public int typeToken = 1;     // <TypeToken> 0=JACombo 1=Arts 2=Ultra 3=Combined
            public string strickenMask;   // <Logical/StrickenMask> Cease/Half_Endure/Full_Endure/Invincible
            public int canReplacedby;     // <Logical/CanReplacedby> 0=不可替换 -1=任意替换 >0=位掩码
            public float notMoveAt;       // <Logical/Not_Move_At>
            public float rotateAt;        // <Logical/Rotate_At>
            public float rotateEnd;       // <Logical/Rotate_End>
            public float rotateSpeed;     // <Logical/Rotate_Speed>
            /// <summary>允许施放的 QTE 状态位掩码（位序号 = XQTEState 值，0=仅普通状态）。</summary>
            public int canCastAtQTE;      // <Logical/CanCastAt_QTE>
            public float notSelectedAt;   // <Logical/Not_Selected_At> 不可选中窗口起点（怪物潜地类技能）
            public float notSelectedEnd;  // <Logical/Not_Selected_End>
            public int qteKey;            // <Logical/QTE_Key> QTE 按键（原版提示用，运行时保留）
            public string exstring;       // <Logical/Exstring> 扩展脚本标签（trap/callguys/aicommand 等）
            public float exstringAt;      // <Logical/Exstring_At>
            public bool rotateServerSync; // <Logical/Rotate_Server_Sync> 转向服务器同步（无服务端，数据保留）

            // Result（命中判定）
            public float resultAt;       // 命中判定帧（秒）
            public float resultRange;    // 判定距离
            public float resultScope;    // 判定角度
            public bool resultLoop;      // 多段判定
            public float resultCycle;    // 多段周期
            public int resultLoopCount;  // 多段次数

            // Hit（受击表现）
            public string hitState;      // Hit_Back / Hit_Fly / ...
            public string hitStateAnim;  // Hit_Back_Front / Hit_Back_Left / ...

            /// <summary>命中特效末段（Hit/XHitData/Fx，P9-4.63；null=无）。</summary>
            public string hitFx;

            // Fx（特效触发，运行期粒子未接入，仅计数与路径）
            public List<string> fxs;

            /// <summary>FX 触发时刻（秒），与 fxs 平行（P9-4.56 At 时序）。</summary>
            public List<float> fxAts;

            /// <summary>FX 结束时刻（秒，0=XML 无 End），与 fxs 平行（P9-4.57 播放时长）。</summary>
            public List<float> fxEnds;

            /// <summary>FX 骨骼挂点原文（null=锚点），与 fxs 平行（P9-4.57 Bone 挂点）。</summary>
            public List<string> fxBones;

            /// <summary>FX 跟随标记（P9-4.74，与 fxs 平行）：XML 显式 false=世界位瞬时播放；
            /// 缺省按跟随（全库显式值仅 false 2969 条、true 0 条，缺省语义不可判定保跟随）。</summary>
            public List<bool> fxFollows;

            /// <summary>FX 本地偏移 OffsetX/Y/Z（与 fxs 平行，缺省 0）。</summary>
            public List<Vector3> fxOffsets;

            /// <summary>FX 缩放 ScaleX/Y/Z（与 fxs 平行，缺省 1）。</summary>
            public List<Vector3> fxScales;

            /// <summary>FX 是否挂在目标身上（原版 Type=TargetBased，与 fxs 平行）。</summary>
            public List<bool> fxTargetBased;

            /// <summary>FX 是否贴地（原版 StickToGround，与 fxs 平行）。</summary>
            public List<bool> fxStickToGround;

            /// <summary>FX 延迟销毁/存活时长（原版 Destroy_Delay，与 fxs 平行，0=未配置）。</summary>
            public List<float> fxDestroyDelays;

            /// <summary>FX 是否属于组合技阶段（原版 Combined，与 fxs 平行）。</summary>
            public List<bool> fxCombined;

            /// <summary>预警前摇秒（P9-4.76，BOSS/精英技能）：预警阶段结束后结算。</summary>
            public float warningAt;

            /// <summary>预警 FX 名（UnderFeet 挂目标脚下）。</summary>
            public string warningFx;

            /// <summary>预警持续秒（=伤害结算时机）。</summary>
            public float warningDuration;

            /// <summary>预警 FX 缩放。</summary>
            public float warningScale = 1f;

            /// <summary>预警挂目标脚下（true）还是施法者前方（false）。</summary>
            public bool warningUnderFeet;

            /// <summary>预警相对施法者的局部偏移（原版 XWarningData.OffsetX/Y/Z，实测 346 条）。</summary>
            public Vector3 warningOffset;

            /// <summary>预警命中全场（原版 AttackAll，实测 15 条；true 时结算不看距离）。</summary>
            public bool warningAttackAll;

            // Audio
            public string audioClip;     // Audio Clip 末段 → 与音效索引对应

            /// <summary>技能音效通道（原版 XAudioData.Channel：Skill 1167 / SkillCombine 316）。</summary>
            public string audioChannel;

            // Ja（连招接续）
            public string jaNext;        // 接续技能名
            public float jaAt;           // 可接续开始
            public float jaEnd;          // 可接续结束

            // Logical
            public float notMoveEnd;     // 位移锁定期结束
            public float canCancelAt;    // 可取消时刻

            /// <summary>移动攻击（原版 Logical.MoveType，实测 9 条 *_run 普攻链）：施法期间不锁移动。</summary>
            public bool moveType;

            // P11-原作复刻：原版 XML 里的完整战斗数据（多段判定/受击/蓄力/组合/QTE/逻辑）
            public List<XResultData> results;   // Result/XResultData，多段技能可有多个
            public List<XHitData> hits;         // Hit/XHitData，与 results 按 Index 对应
            public List<XChargeData> charges;   // Charge/XChargeData
            public List<XCombinedData> combined; // Combined/XCombinedData
            public List<XQTEData> qtes;         // Logical/QTEData/XQTEData
            public List<XCameraEffectData> cameraEffects; // CameraEffect/XCameraEffectData
            public List<XCameraPostEffectData> postEffects; // CameraPostEffect（RadialBlur 等）

            /// <summary>召唤物（原版 Mob/XMobUnitData，P9-4.77）。</summary>
            public List<XMobUnitData> mobs;

            /// <summary>位移操控（原版 Manipulation/XManipulationData，P9-4.78）。</summary>
            public List<XManipulationData> manipulations;

            // 顶层施法语义（P9-4.80）：实测取值分布见各字段注释
            /// <summary>技能位置序号（连招/技能树槽位：a2=1、a3=2…，冲锋系=15；仅数据，无引擎消费方可考）。</summary>
            public int skillPosition;
            /// <summary>是否需要目标（显式 false 1151 条；缺省 true=需要）。</summary>
            public bool needTarget = true;
            /// <summary>施法期间忽略碰撞（显式 true 45 条；本工程位移本身不做碰撞）。</summary>
            public bool ignoreCollision;
            /// <summary>仅作为组合技子阶段使用（显式 true 619 条，均为 *_start/_loop/_end 子脚本）。</summary>
            public bool forCombinedOnly;
            /// <summary>背向衰减（显式 0.5 共 9 条；缺省 0.75，语义无引擎参考）。</summary>
            public float backTowardsDecline = 0.75f;
            /// <summary>最小施法距离（显式 119 条，2~13m；施法距离下限）。</summary>
            public float castRangeLower;
            /// <summary>施法扇形角度偏移（显式 29 条，±180；语义无引擎参考）。</summary>
            public float castScopeShift;

            /// <summary>技能链（原版 Chain/XCastChain）：At 时刻链式施放另一个技能脚本。</summary>
            public XCastChain chain;

            /// <summary>技能脚本钩子（原版 Script/XScriptData，P9-4.81）：四个生命周期钩子名。</summary>
            public XScriptData script;

            /// <summary>是否支持多方向攻击（原版 MultipleAttackSupported；实测 9 个弓手/法师普攻链脚本）。</summary>
            public bool multipleAttackSupported;

            /// <summary>PVP 专用脚本名（原版 PVP_Script_Name；本工程无 PVP 场景，仅数据保留）。</summary>
            public string pvpScriptName;

            /// <summary>连招接续点（原版 Ja/XJAData.Point，与 End 同值，实测弓手/法师普攻链）。</summary>
            public float jaPoint;

            // CameraMotion（技能运镜）：Motion3D 指向 Animation/Main_Camera/xxx
            public string cameraMotion;      // <CameraMotion/Motion3D>
            public bool cameraMotionLookAt = true; // <LookAt_Target>
            public string cameraMotionCoordinate;  // <Coordinate>World / Self / Camera

            /// <summary>相机回正时长（秒，原版 XSkillData.CameraTurnBack，缺省 1）。</summary>
            public float cameraTurnBack = 1f;

            public bool suppressPlayer;
            public bool attackOnHitDown = true;
            public bool association;
            public string associationSkill;
            public float preservedStrength;
            public float preservedEndAt;
        }

        static Dictionary<string, string> _index;   // skill 名小写 → 文件路径
        static readonly Dictionary<string, XSkillData> _cache = new Dictionary<string, XSkillData>();
        /// <summary>CanCastAt_QTE 轻量查询缓存（技能名 → 位掩码）。</summary>
        static readonly Dictionary<string, int> _castMaskCache = new Dictionary<string, int>();

        /// <summary>
        /// P9-4.44 orc 变体别名：AttackPool 用动画名（Monster_orc_attack），原版脚本是
        /// 颜色变体名（green_attack/black_sideattack/blue_heavyattack/black_dashattack）。
        /// 命中别名直接换查（dashattack 的普通名文件是组合技无判定帧，须指向 black_ 变体）。
        /// </summary>
        static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
        {
            { "monster_orc_attack", "monster_orc_green_attack" },
            { "monster_orc_sideattack", "monster_orc_black_sideattack" },
            { "monster_orc_heavyattack", "monster_orc_blue_heavyattack" },
            { "monster_orc_dashattack", "monster_orc_black_dashattack" },
        };

        /// <summary>扫描 skillpackage 树建索引（key=文件名不含扩展名，小写）。返回条目数。</summary>
        public static int Init()
        {
            if (_index != null) return _index.Count;
            _index = new Dictionary<string, string>();
            string root = Path.Combine(OriginalResLoader.Root, "textassets", "skillpackage");
            if (!Directory.Exists(root)) return 0;
            foreach (var f in Directory.GetFiles(root, "*.txt", SearchOption.AllDirectories))
            {
                string key = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                _index[key] = f;
            }
            return _index.Count;
        }

        public static bool Exists(string skill)
        {
            Init();
            if (skill == null) return false;
            string key = skill.ToLowerInvariant();
            return _index.ContainsKey(key) || (Aliases.TryGetValue(key, out var aliased) && _index.ContainsKey(aliased));
        }

        /// <summary>
        /// 只取 Logical/CanCastAt_QTE 位掩码（文本扫描，不解析整份技能）：
        /// 供"当前状态下能接哪些技能"的查询用，避免为一次查找全量编译整职业技能。
        /// </summary>
        public static int PeekCanCastAtQTE(string skill)
        {
            Init();
            if (string.IsNullOrEmpty(skill)) return 0;
            string key = skill.ToLowerInvariant();
            if (_castMaskCache.TryGetValue(key, out int cached)) return cached;

            int value = 0;
            if (_index.TryGetValue(key, out string path) && !string.IsNullOrEmpty(path))
            {
                try
                {
                    string text = File.ReadAllText(path);
                    const string open = "<CanCastAt_QTE>";
                    const string close = "</CanCastAt_QTE>";
                    int i = text.IndexOf(open, System.StringComparison.Ordinal);
                    if (i >= 0)
                    {
                        i += open.Length;
                        int j = text.IndexOf(close, i, System.StringComparison.Ordinal);
                        if (j > i) int.TryParse(text.Substring(i, j - i).Trim(), out value);
                    }
                }
                catch (System.Exception)
                {
                    value = 0;
                }
            }
            _castMaskCache[key] = value;
            return value;
        }

        /// <summary>按技能名加载解析（含缓存）；别名表先行（orc 变体）；不存在返回 null。
        /// applyOverrides=false 供编辑器取原始脚本（绕过覆盖合并）。</summary>
        public static XSkillData Load(string skill, bool applyOverrides = true)
        {
            Init();
            if (skill == null) return null;
            string key = skill.ToLowerInvariant();
            if (_cache.TryGetValue(key, out var cached)) return cached;
            // P9-4.44：别名优先——pool 动画名 → 原版变体脚本（dashattack 普通名是组合技须绕开）
            if (!_index.TryGetValue(key, out var path) || Aliases.ContainsKey(key))
            {
                if (Aliases.TryGetValue(key, out var aliased))
                {
                    key = aliased;
                    if (_cache.TryGetValue(key, out cached)) return cached;
                    _index.TryGetValue(key, out path);
                }
            }
            if (path == null) return null;
            var data = ParseFile(path);
            if (data != null)
            {
                // P7-2 接线（Strangler）：SkillTimelineOverrides 覆盖合并（无覆盖资产时零行为变化）
                if (applyOverrides)
                {
                    SkillTimelineDocument doc;
                    if (SkillTimelineOverrideStore.TryGet(key, out doc))
                        SkillTimelineOverrideApplier.ApplyToRaw(doc, data);
                }
                _cache[key] = data;
                _cache[skill.ToLowerInvariant()] = data;  // 别名与实名共用缓存
            }
            return data;
        }

        /// <summary>清空解析缓存（P8-2）：key=null 全清；指定 key 时连同别名互指条目一起清。
        /// 供编辑器在覆盖资产变更后主动失效；显式调用才生效，不改加载语义。</summary>
        public static void ClearCache(string key = null)
        {
            if (string.IsNullOrEmpty(key))
            {
                _cache.Clear();
                _castMaskCache.Clear();
                return;
            }

            string lower = key.ToLowerInvariant();
            var toRemove = new List<string> { lower };
            string aliased;
            if (Aliases.TryGetValue(lower, out aliased)) toRemove.Add(aliased);
            foreach (var kv in Aliases)
                if (kv.Value == lower) toRemove.Add(kv.Key);
            for (int i = 0; i < toRemove.Count; i++)
            {
                _cache.Remove(toRemove[i]);
                _castMaskCache.Remove(toRemove[i]);
            }
        }

        static XSkillData ParseFile(string path)
        {
            try
            {
                var doc = new XmlDocument();
                doc.Load(path);
                var rootEl = doc.SelectSingleNode("XSkillData") as XmlElement;
                if (rootEl == null) return null;

                var d = new XSkillData();
                d.name = Text(rootEl, "Name");
                d.clipName = Text(rootEl, "ClipName");
                d.clip = LastSeg(d.clipName);
                d.time = Float(rootEl, "Time");
                d.coolDown = Float(rootEl, "CoolDown");
                d.castRangeUpper = Float(rootEl, "Cast_Range_Upper");
                d.castScope = Float(rootEl, "Cast_Scope");
                // 原版仅普攻/部分技能显式写 TypeToken；缺省按 Arts，避免被误判为普攻连招
                if (rootEl.SelectSingleNode("TypeToken") != null)
                {
                    d.typeToken = Int(rootEl, "TypeToken");
                    if (d.typeToken < 0 || d.typeToken > 3) d.typeToken = 1;
                }

                // Result：原版可有多个 XResultData（多段判定），全部保留
                d.results = new List<XResultData>();
                foreach (XmlNode node in rootEl.SelectNodes("Result/XResultData"))
                {
                    var el = node as XmlElement;
                    if (el != null) d.results.Add(ParseResult(el));
                }
                if (d.results.Count > 0)
                {
                    XResultData first = d.results[0];
                    d.resultAt = first.At;
                    d.resultRange = first.Range;
                    d.resultScope = first.Scope;
                    d.resultLoop = first.Loop;
                    d.resultCycle = first.Cycle;
                    d.resultLoopCount = first.Loop_Count;
                }

                // Hit：受击表现数据（Index 与 Result 对应）
                d.hits = new List<XHitData>();
                foreach (XmlNode node in rootEl.SelectNodes("Hit/XHitData"))
                {
                    var el = node as XmlElement;
                    if (el != null) d.hits.Add(ParseHit(el));
                }
                if (d.hits.Count > 0)
                {
                    d.hitState = d.hits[0].State.ToString();
                    d.hitStateAnim = d.hits[0].State_Animation.ToString();
                    d.hitFx = LastSeg(d.hits[0].Fx);
                }

                // Charge：冲锋/位移曲线
                d.charges = new List<XChargeData>();
                foreach (XmlNode node in rootEl.SelectNodes("Charge/XChargeData"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    d.charges.Add(new XChargeData
                    {
                        At = Float(el, "At"),
                        End = Float(el, "End"),
                        Offset = Float(el, "Offset"),
                        Height = Float(el, "Height"),
                        SideOffset = Float(el, "SideOffset"),
                        Rotation_Speed = Float(el, "Rotation_Speed"),
                        Using_Curve = Bool(el, "Using_Curve"),
                        Curve_Forward = Text(el, "Curve_Forward"),
                        Curve_Side = Text(el, "Curve_Side"),
                        Using_Up = Bool(el, "Using_Up"),
                        Curve_Up = Text(el, "Curve_Up"),
                        // 原版默认 StandOnAtEnd=true；实测 52 条显式 false（结束时保持空中高度）
                        StandOnAtEnd = el.SelectSingleNode("StandOnAtEnd") == null || Bool(el, "StandOnAtEnd"),
                        // 瞄准目标（实测 40 条显式 true：蓄力方向改为朝向当前目标）
                        AimTarget = Bool(el, "AimTarget"),
                    });
                }

                // Combined：组合技阶段（冲刺/冲锋类）
                d.combined = new List<XCombinedData>();
                foreach (XmlNode node in rootEl.SelectNodes("Combined/XCombinedData"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    d.combined.Add(new XCombinedData
                    {
                        Index = Int(el, "Index"),
                        Name = Text(el, "Name"),
                        At = Float(el, "At"),
                        End = Float(el, "End"),
                        Override_Presentation = Bool(el, "Override_Presentation"),
                    });
                }

                // QTE 窗口
                d.qtes = new List<XQTEData>();
                foreach (XmlNode node in rootEl.SelectNodes("Logical/QTEData/XQTEData"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    d.qtes.Add(new XQTEData
                    {
                        QTE = Int(el, "QTE"),
                        At = Float(el, "At"),
                        End = Float(el, "End"),
                    });
                }

                // 镜头效果（震屏/FOV）：与 Fx 同级，按 At 触发
                d.cameraEffects = new List<XCameraEffectData>();
                foreach (XmlNode node in rootEl.SelectNodes("CameraEffect/XCameraEffectData"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    var cam = new XCameraEffectData
                    {
                        At = Float(el, "At"),
                        Time = Float(el, "Time"),
                        Frequency = Float(el, "Frequency"),
                        FovAmp = Float(el, "FovAmp"),
                        AmplitudeX = Float(el, "AmplitudeX"),
                        AmplitudeY = Float(el, "AmplitudeY"),
                        AmplitudeZ = Float(el, "AmplitudeZ"),
                        Random = Bool(el, "Random"),
                    };
                    if (cam.Time <= 0f) cam.Time = 0.2f;
                    if (cam.Frequency <= 0f) cam.Frequency = 20f;
                    // 轴开关只显式写 false（ShakeX 21 / ShakeY 35 / ShakeZ 21），缺省保留 true
                    if (el.SelectSingleNode("ShakeX") != null) cam.ShakeX = Bool(el, "ShakeX");
                    if (el.SelectSingleNode("ShakeY") != null) cam.ShakeY = Bool(el, "ShakeY");
                    if (el.SelectSingleNode("ShakeZ") != null) cam.ShakeZ = Bool(el, "ShakeZ");
                    if (Text(el, "Coordinate") == "Camera") cam.Coordinate = XCameraMotionSpace.Camera;
                    else if (Text(el, "Coordinate") == "Self") cam.Coordinate = XCameraMotionSpace.Self;
                    // 原版 XCameraEffectData.Combined：蓄力阶段震屏（显式 true 233 条，全为 EX/冲锋类），缺省 false
                    cam.Combined = Bool(el, "Combined");
                    d.cameraEffects.Add(cam);
                }

                // 镜头后处理（原版 CameraPostEffect：At/End/Effect，实测只有 RadialBlur）
                d.postEffects = new List<XCameraPostEffectData>();
                foreach (XmlNode node in rootEl.SelectNodes("CameraPostEffect"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    string effect = Text(el, "Effect");
                    // 大招黑幕（原版 Solid_At/Solid_End/SolidBlack）：Effect 缺失但 Solid_End>0
                    // 也须保留（实测真空连爆无 Effect 节点、仅黑幕 4.47s）
                    float solidEnd = Mathf.Max(0f, Float(el, "Solid_End"));
                    if (string.IsNullOrEmpty(effect) && solidEnd <= 0f) continue;
                    var post = new XCameraPostEffectData
                    {
                        At = Mathf.Max(0f, Float(el, "At")),
                        End = Mathf.Max(0f, Float(el, "End")),
                        Effect = effect,
                        Solid_At = Mathf.Max(0f, Float(el, "Solid_At")),
                        Solid_End = solidEnd,
                        SolidBlack = Bool(el, "SolidBlack"),
                    };
                    if (post.End <= post.At) post.End = post.At + 0.3f;
                    d.postEffects.Add(post);
                }

                d.fxs = new List<string>();
                d.fxAts = new List<float>();
                d.fxEnds = new List<float>();
                d.fxBones = new List<string>();
                d.fxFollows = new List<bool>();
                d.fxOffsets = new List<Vector3>();
                d.fxScales = new List<Vector3>();
                d.fxTargetBased = new List<bool>();
                d.fxStickToGround = new List<bool>();
                d.fxDestroyDelays = new List<float>();
                d.fxCombined = new List<bool>();
                foreach (XmlNode fx in rootEl.SelectNodes("Fx/XFxData"))
                {
                    var el = fx as XmlElement;
                    var fxPath = Text(el, "Fx");
                    if (string.IsNullOrEmpty(fxPath)) continue;
                    d.fxs.Add(fxPath);
                    d.fxAts.Add(Mathf.Max(0f, Float(el, "At")));
                    d.fxEnds.Add(Mathf.Max(0f, Float(el, "End")));
                    d.fxBones.Add(Text(el, "Bone"));
                    // P9-4.74：Follow 显式 false=世界位；缺省/true=跟随
                    d.fxFollows.Add(Text(el, "Follow") != "false");
                    // 原版 XFxData 放置参数：偏移/缩放/挂目标/贴地/销毁延迟
                    d.fxOffsets.Add(new Vector3(Float(el, "OffsetX"), Float(el, "OffsetY"), Float(el, "OffsetZ")));
                    d.fxScales.Add(new Vector3(
                        el.SelectSingleNode("ScaleX") != null ? Float(el, "ScaleX") : 1f,
                        el.SelectSingleNode("ScaleY") != null ? Float(el, "ScaleY") : 1f,
                        el.SelectSingleNode("ScaleZ") != null ? Float(el, "ScaleZ") : 1f));
                    d.fxTargetBased.Add(Text(el, "Type") == "TargetBased");
                    d.fxStickToGround.Add(Bool(el, "StickToGround"));
                    d.fxDestroyDelays.Add(Mathf.Max(0f, Float(el, "Destroy_Delay")));
                    d.fxCombined.Add(Bool(el, "Combined"));
                }

                // Mob：召唤物（LifewithinSkill 缺省 false=不随技能销毁）
                d.mobs = new List<XMobUnitData>();
                foreach (XmlNode node in rootEl.SelectNodes("Mob/XMobUnitData"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    d.mobs.Add(new XMobUnitData
                    {
                        At = Mathf.Max(0f, Float(el, "At")),
                        TemplateID = Int(el, "TemplateID"),
                        LifewithinSkill = Bool(el, "LifewithinSkill"),
                        Offset_At_X = Float(el, "Offset_At_X"),
                        Offset_At_Y = Float(el, "Offset_At_Y"),
                        Offset_At_Z = Float(el, "Offset_At_Z"),
                    });
                }

                // Manipulation：At~End 的位移/旋转操控（OffsetX/Z 为施法者局部方向）
                d.manipulations = new List<XManipulationData>();
                foreach (XmlNode node in rootEl.SelectNodes("Manipulation/XManipulationData"))
                {
                    var el = node as XmlElement;
                    if (el == null) continue;
                    d.manipulations.Add(new XManipulationData
                    {
                        At = Mathf.Max(0f, Float(el, "At")),
                        End = Mathf.Max(0f, Float(el, "End")),
                        OffsetX = Float(el, "OffsetX"),
                        OffsetZ = Float(el, "OffsetZ"),
                        Degree = Float(el, "Degree"),
                        Radius = Float(el, "Radius"),
                        Force = Float(el, "Force"),
                    });
                }

                var audio = rootEl.SelectSingleNode("Audio/XAudioData") as XmlElement;
                if (audio != null)
                {
                    d.audioClip = LastSeg(Text(audio, "Clip"));
                    d.audioChannel = Text(audio, "Channel");
                }

                // 技能运镜（原版 CameraMotion）：Motion3D 为相机动画路径，Coordinate 决定偏移空间
                var camMotion = rootEl.SelectSingleNode("CameraMotion") as XmlElement;
                if (camMotion != null)
                {
                    d.cameraMotion = Text(camMotion, "Motion3D");
                    if (camMotion.SelectSingleNode("LookAt_Target") != null)
                        d.cameraMotionLookAt = Bool(camMotion, "LookAt_Target");
                    d.cameraMotionCoordinate = Text(camMotion, "Coordinate");
                }

                // 原版 XSkillData.CameraTurnBack：技能结束后相机回正时长（缺省 1s）
                if (rootEl.SelectSingleNode("CameraTurnBack") != null)
                    d.cameraTurnBack = Float(rootEl, "CameraTurnBack");

                // 顶层施法语义（P9-4.80）：显式节点才覆盖，缺省保留原版默认值
                if (rootEl.SelectSingleNode("SkillPosition") != null) d.skillPosition = Int(rootEl, "SkillPosition");
                if (rootEl.SelectSingleNode("NeedTarget") != null) d.needTarget = Bool(rootEl, "NeedTarget");
                if (rootEl.SelectSingleNode("IgnoreCollision") != null) d.ignoreCollision = Bool(rootEl, "IgnoreCollision");
                if (rootEl.SelectSingleNode("ForCombinedOnly") != null) d.forCombinedOnly = Bool(rootEl, "ForCombinedOnly");
                if (rootEl.SelectSingleNode("BackTowardsDecline") != null)
                    d.backTowardsDecline = Float(rootEl, "BackTowardsDecline");
                if (rootEl.SelectSingleNode("Cast_Range_Lower") != null) d.castRangeLower = Float(rootEl, "Cast_Range_Lower");
                if (rootEl.SelectSingleNode("Cast_Scope_Shift") != null) d.castScopeShift = Float(rootEl, "Cast_Scope_Shift");
                if (rootEl.SelectSingleNode("MultipleAttackSupported") != null)
                    d.multipleAttackSupported = Bool(rootEl, "MultipleAttackSupported");
                d.pvpScriptName = Text(rootEl, "PVP_Script_Name");

                // 技能链：At 时刻按 Name 链式施放另一个技能脚本（实测仅学者重磅炸弹 → Monster_duck_bomb）
                var chainEl = rootEl.SelectSingleNode("Chain") as XmlElement;
                if (chainEl != null)
                {
                    d.chain = new XCastChain
                    {
                        At = Float(chainEl, "At"),
                        TemplateID = Int(chainEl, "TemplateID"),
                        Name = Text(chainEl, "Name"),
                    };
                }

                // 技能脚本钩子（原版 Script）：Start/Update/Result/Stop 四名，缺省不启用。
                // 实测全库仅 14 个脚本：Disappear / CallBomber / checkInput / canfirecharge
                var scriptEl = rootEl.SelectSingleNode("Script") as XmlElement;
                if (scriptEl != null)
                {
                    string startHook = Text(scriptEl, "Start_Name");
                    string updateHook = Text(scriptEl, "Update_Name");
                    string resultHook = Text(scriptEl, "Result_Name");
                    string stopHook = Text(scriptEl, "Stop_Name");
                    bool any = !string.IsNullOrEmpty(startHook) || !string.IsNullOrEmpty(updateHook)
                               || !string.IsNullOrEmpty(resultHook) || !string.IsNullOrEmpty(stopHook);
                    if (any)
                    {
                        d.script = new XScriptData
                        {
                            Enabled = true,
                            StartHook = startHook,
                            UpdateHook = updateHook,
                            ResultHook = resultHook,
                            StopHook = stopHook,
                        };
                    }
                }

                var ja = rootEl.SelectSingleNode("Ja/XJAData") as XmlElement;
                if (ja != null)
                {
                    d.jaNext = Text(ja, "Name");
                    d.jaAt = Float(ja, "At");
                    d.jaEnd = Float(ja, "End");
                    d.jaPoint = Float(ja, "Point");
                }

                var logical = rootEl.SelectSingleNode("Logical") as XmlElement;
                if (logical != null)
                {
                    d.strickenMask = Text(logical, "StrickenMask");
                    d.canReplacedby = Int(logical, "CanReplacedby");
                    d.notMoveAt = Float(logical, "Not_Move_At");
                    d.notMoveEnd = Float(logical, "Not_Move_End");
                    d.rotateAt = Float(logical, "Rotate_At");
                    d.rotateEnd = Float(logical, "Rotate_End");
                    d.rotateSpeed = Float(logical, "Rotate_Speed");
                    d.canCastAtQTE = Int(logical, "CanCastAt_QTE");
                    d.canCancelAt = Float(logical, "CanCancelAt");
                    d.notSelectedAt = Float(logical, "Not_Selected_At");
                    d.notSelectedEnd = Float(logical, "Not_Selected_End");
                    d.qteKey = Int(logical, "QTE_Key");
                    d.exstring = Text(logical, "Exstring");
                    d.exstringAt = Float(logical, "Exstring_At");
                    d.rotateServerSync = Bool(logical, "Rotate_Server_Sync");
                    d.moveType = Bool(logical, "MoveType");
                    d.suppressPlayer = Bool(logical, "SuppressPlayer");
                    if (logical.SelectSingleNode("AttackOnHitDown") != null)
                        d.attackOnHitDown = Bool(logical, "AttackOnHitDown");
                    d.association = Bool(logical, "Association");
                    d.associationSkill = Text(logical, "Association_Skill");
                    d.preservedStrength = Float(logical, "PreservedStrength");
                    d.preservedEndAt = Float(logical, "PreservedEndAt");
                }

                // P9-4.76：预警数据（BOSS/精英技能，127 个脚本实锤）
                var warn = rootEl.SelectSingleNode("Warning/XWarningData") as XmlElement
                           ?? rootEl.SelectSingleNode("XWarningData") as XmlElement;
                if (warn != null)
                {
                    d.warningAt = Float(warn, "At");
                    d.warningFx = LastSeg(Text(warn, "Fx"));
                    d.warningDuration = Float(warn, "FxDuration");
                    d.warningScale = Float(warn, "Scale");
                    if (d.warningScale <= 0f) d.warningScale = 1f;
                    d.warningUnderFeet = Bool(warn, "UnderFeet");
                    d.warningOffset = new Vector3(Float(warn, "OffsetX"), Float(warn, "OffsetY"), Float(warn, "OffsetZ"));
                    d.warningAttackAll = Bool(warn, "AttackAll");
                }
                return d;
            }
            catch (System.Exception ex)
            {
                XDebug.singleton.AddErrorLog("[SkillData] 解析失败 " + path + " : " + ex.Message);
                return null;
            }
        }

        /// <summary>解析单个 Result 节点为运行时判定数据（字段名对齐原版 XResultData）。</summary>
        static XResultData ParseResult(XmlElement el)
        {
            var r = new XResultData
            {
                At = Float(el, "At"),
                Range = Float(el, "Range"),
                Scope = Float(el, "Scope"),
                Low_Range = Float(el, "Low_Range"),
                Offset_X = Float(el, "Offset_X"),
                Offset_Z = Float(el, "Offset_Z"),
                Loop = Bool(el, "Loop"),
                Cycle = Float(el, "Cycle"),
                Loop_Count = Int(el, "Loop_Count"),
                Group = Bool(el, "Group"),
                Group_Count = Int(el, "Group_Count"),
                Angle_Step = Int(el, "Angle_Step"),
                Time_Step = Float(el, "Time_Step"),
                Deviation_Angle = Int(el, "Deviation_Angle"),
                // 原版多段旋转方向与无扇形（矩形）判定的角度偏移（golem 多束激光按角度分布）
                Clockwise = Bool(el, "Clockwise"),
                None_Sector_Angle_Shift = Int(el, "None_Sector_Angle_Shift"),
                Token = Int(el, "Token"),
                Attack_Only_Target = Bool(el, "Attack_Only_Target"),
                Rect_HalfEffect = Bool(el, "Rect_HalfEffect"),
                LongAttackEffect = Bool(el, "LongAttackEffect"),
                Warning = Bool(el, "Warning"),
                Warning_Idx = Int(el, "Warning_Idx"),
            };
            // 原版脚本基本不写 Attack_All/Attack_Only_Target；默认命中范围内全部目标（与副本群怪一致）
            r.Attack_All = !r.Attack_Only_Target;

            if (el.SelectSingleNode("Sector_Type") != null)
                r.Sector_Type = Bool(el, "Sector_Type");
            if (Text(el, "Affect_Direction") == "ChargeDir")
                r.Affect_Direction = XResultAffectDirection.ChargeDir;

            var longAttack = el.SelectSingleNode("LongAttackData") as XmlElement;
            if (longAttack != null)
            {
                var la = new XLongAttackResultData
                {
                    Lifetime = Float(longAttack, "Lifetime"),
                    Velocity = Float(longAttack, "Velocity"),
                    Radius = Float(longAttack, "Radius"),
                    Prefab = LastSeg(Text(longAttack, "Prefab")),
                    TriggerAtEnd = Bool(longAttack, "TriggerAtEnd"),
                    End_Fx = LastSeg(Text(longAttack, "End_Fx")),
                    EndFx_LifeTime = Float(longAttack, "EndFx_LifeTime"),
                    Audio = LastSeg(Text(longAttack, "Audio")),
                    End_Audio = LastSeg(Text(longAttack, "End_Audio")),
                    // 原版音效通道（data 实测只有 Skill / Motion）
                    Audio_Channel = ParseAudioChannel(Text(longAttack, "Audio_Channel")),
                    End_Audio_Channel = ParseAudioChannel(Text(longAttack, "End_Audio_Channel")),
                    // 发射点局部偏移 / 连发 / 发射角
                    At_X = Float(longAttack, "At_X"),
                    At_Y = Float(longAttack, "At_Y"),
                    At_Z = Float(longAttack, "At_Z"),
                    FireAngle = Int(longAttack, "FireAngle"),
                    Refine_Cycle = Float(longAttack, "Refine_Cycle"),
                    Refine_Count = Int(longAttack, "Refine_Count"),
                    HitGround_Fx = LastSeg(Text(longAttack, "HitGround_Fx")),
                    HitGroundFx_LifeTime = Float(longAttack, "HitGroundFx_LifeTime"),
                };
                if (Text(longAttack, "Type") == "Plane") la.Type = XResultBulletType.Plane;
                // 以下字段 XML 只显式写 false（WithCollision 55 / TriggerOnce 175 /
                // FlyWithTerrain 89 / AimTargetCenter 202），缺省须保留结构体默认值，
                // 不能无条件 Bool() 覆盖成 false
                if (longAttack.SelectSingleNode("WithCollision") != null)
                    la.WithCollision = Bool(longAttack, "WithCollision");
                if (longAttack.SelectSingleNode("TriggerOnce") != null)
                    la.TriggerOnce = Bool(longAttack, "TriggerOnce");
                if (longAttack.SelectSingleNode("FlyWithTerrain") != null)
                    la.FlyWithTerrain = Bool(longAttack, "FlyWithTerrain");
                if (longAttack.SelectSingleNode("AimTargetCenter") != null)
                    la.AimTargetCenter = Bool(longAttack, "AimTargetCenter");
                if (longAttack.SelectSingleNode("Follow") != null)
                    la.Follow = Bool(longAttack, "Follow");
                if (longAttack.SelectSingleNode("EndFx_Ground") != null)
                    la.EndFx_Ground = Bool(longAttack, "EndFx_Ground");
                r.LongAttackData = la;
                if (!r.LongAttackEffect) r.LongAttackEffect = true;
            }
            return r;
        }

        /// <summary>解析单个 Hit 节点为受击表现数据（字段名对齐原版 XHitData）。</summary>
        static XHitData ParseHit(XmlElement el)
        {
            var h = new XHitData
            {
                Time_Present_Straight = Float(el, "Time_Present_Straight"),
                Time_Hard_Straight = Float(el, "Time_Hard_Straight"),
                Offset = Float(el, "Offset"),
                Height = Float(el, "Height"),
                Fx = LastSeg(Text(el, "Fx")),
                CurveUsing = Bool(el, "CurveUsing"),
                Random_Range = Float(el, "Random_Range"),
                FreezeDuration = Float(el, "FreezeDuration"),
                // 原版默认 false=冻结发生在硬直相位；实测 8 条显式 true（Present 相位冻结）
                FreezePresent = Bool(el, "FreezePresent"),
                Additional_Using_Default = Bool(el, "Additional_Using_Default"),
                Additional_Hit_Time_Present_Straight = Float(el, "Additional_Hit_Time_Present_Straight"),
                Additional_Hit_Time_Hard_Straight = Float(el, "Additional_Hit_Time_Hard_Straight"),
                Additional_Hit_Offset = Float(el, "Additional_Hit_Offset"),
                Additional_Hit_Height = Float(el, "Additional_Hit_Height"),
            };
            XBeHitState state;
            if (System.Enum.TryParse(Text(el, "State"), out state)) h.State = state;
            XBeHitState_Animation anim;
            if (System.Enum.TryParse(Text(el, "State_Animation"), out anim)) h.State_Animation = anim;
            // 受击 FX 跟随/贴地（Fx_Follow 只显式写 false 32 条，缺省保留 true）
            if (el.SelectSingleNode("Fx_Follow") != null) h.Fx_Follow = Bool(el, "Fx_Follow");
            if (el.SelectSingleNode("Fx_StickToGround") != null) h.Fx_StickToGround = Bool(el, "Fx_StickToGround");
            return h;
        }

        static string Text(XmlElement el, string tag)
        {
            var n = el != null ? el.SelectSingleNode(tag) : null;
            return n?.InnerText;
        }

        /// <summary>原版音效通道文本 → 框架通道（缺省/未知按 Skill）。</summary>
        static NewFramework.Platform.AudioChannel ParseAudioChannel(string text)
        {
            NewFramework.Platform.AudioChannel channel;
            if (!string.IsNullOrEmpty(text) && System.Enum.TryParse(text, out channel)) return channel;
            return NewFramework.Platform.AudioChannel.Skill;
        }

        static string LastSeg(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            int i = path.LastIndexOf('/');
            return i >= 0 ? path.Substring(i + 1) : path;
        }

        static float Float(XmlElement el, string tag)
        {
            var s = Text(el, tag);
            float v;
            return s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f;
        }

        static int Int(XmlElement el, string tag)
        {
            var s = Text(el, tag);
            int v;
            return s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        static bool Bool(XmlElement el, string tag)
        {
            var s = Text(el, tag);
            return s == "true" || s == "True";
        }
    }
}
