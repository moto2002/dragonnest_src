using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版特效运行期重建播放器（P9-4.15）。
    ///
    /// 背景见 OriginalResLoader：原版刀光类 FX prefab 的 Mesh 顶点数据被剥离
    /// （readable=False），无法离线导出几何体，因此运行期用「程序化面片 +
    /// 原版贴图 + 原版材质动画通道」重建视觉表现：
    ///   1. 按 ofx.json 的 GameObject 树重建层级与局部变换；
    ///   2. 每个 MeshRenderer 节点生成 XY 平面面片（尺寸取自原版 Mesh 的 AABB）；
    ///   3. 材质用内置 Particles/Alpha Blended（对应原版 ParticleAlphaBlend）；
    ///   4. 动画通道按导出顺序做语义近似映射：
    ///      ch[1]/ch[2] -> UV 偏移滚动，ch[4] -> 透明度渐变（其余通道记录但暂不映射）。
    ///
    /// 播放由 OnEnable 自动重启（配合 FxService 的 GameObjectPool 复用）；
    /// 非循环播放到时长后隐藏面片等待复用。
    /// </summary>
    public sealed class OriginalFxPlayer : MonoBehaviour
    {
        private OriginalResLoader.OFx _fx;
        private OriginalResLoader.OAnim _anim;
        private float _time;
        private bool _playing;

        private sealed class RendRef
        {
            public string Path;
            public MeshRenderer Renderer;
            public Material Mat;
            public float AlphaBase = 1f;

            /// <summary>原版 tint 基色（RGB 保留，alpha 由动画通道调制）。</summary>
            public Color TintBase = Color.white;

            /// <summary>贴图为纵向帧序列时的帧数（0/1 = 普通单帧贴图）。</summary>
            public int Frames = 1;
        }

        /// <summary>原版 VFX 图集单帧高度（实测 VFX_Data 系列为 32px 高的纵向序列）。</summary>
        private const int VfxFrameHeight = 32;

        private readonly List<RendRef> _rends = new List<RendRef>();

        public bool IsPlaying => _playing;
        public float NormalizedTime => _anim == null || _anim.duration <= 0f
            ? 1f : Mathf.Clamp01(_time / _anim.duration);

        /// <summary>按离线导出数据构建特效实例。失败返回 null。</summary>
        public static GameObject Build(string name, Transform parent = null)
        {
            var fx = OriginalResLoader.LoadFx(name);
            if (fx == null || fx.nodes == null || fx.nodes.Length == 0) return null;

            var root = new GameObject("OriginalFx_" + name);
            var map = new Dictionary<string, Transform>();

            var nodes = fx.nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                var go = new GameObject(string.IsNullOrEmpty(n.n) ? "fx_node" + i : n.n);
                var t = go.transform;
                t.localPosition = ToVec(n.pos);
                t.localRotation = ToQuat(n.rot);
                t.localScale = n.scale != null && n.scale.Length >= 3
                    ? new Vector3(n.scale[0], n.scale[1], n.scale[2]) : Vector3.one;
                map[n.n] = t;

                if (n.mat != null && !string.IsNullOrEmpty(n.mat.tex))
                {
                    BuildRenderer(go, n, t);
                }
            }
            // 第二遍挂父级（父节点可能在后面创建）
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                if (map.TryGetValue(n.n, out var self) && self != null)
                {
                    if (!string.IsNullOrEmpty(n.p) && map.TryGetValue(n.p, out var papa) && papa != null && papa != self)
                        self.SetParent(papa, false);
                    else
                        self.SetParent(root.transform, false);
                }
            }

            var player = root.AddComponent<OriginalFxPlayer>();
            player.Init(fx);
            if (parent != null) root.transform.SetParent(parent, false);
            return root;
        }

        private static Vector3 ToVec(float[] v)
        {
            return v != null && v.Length >= 3 ? new Vector3(v[0], v[1], v[2]) : Vector3.zero;
        }

        private static Quaternion ToQuat(float[] q)
        {
            return q != null && q.Length >= 4 ? new Quaternion(q[0], q[1], q[2], q[3]) : Quaternion.identity;
        }

        private static void BuildRenderer(GameObject go, OriginalResLoader.OFxNode n, Transform t)
        {
            // 原版 Mesh 顶点被剥离 -> 用 AABB 尺寸生成 XY 面片（刀光贴在 XY 平面，沿 Z 拉伸）
            float ex = 0.5f, ey = 0.5f, cz = 0f;
            if (n.meshBounds != null && n.meshBounds.e != null && n.meshBounds.e.Length >= 3)
            {
                ex = Mathf.Max(0.01f, n.meshBounds.e[0]);
                ey = Mathf.Max(0.01f, n.meshBounds.e[1]);
                cz = n.meshBounds.c != null && n.meshBounds.c.Length >= 3 ? n.meshBounds.c[2] : 0f;
            }

            var mesh = new Mesh { name = go.name + "_quad" };
            mesh.vertices = new[]
            {
                new Vector3(-ex, -ey, cz), new Vector3(ex, -ey, cz),
                new Vector3(ex, ey, cz), new Vector3(-ex, ey, cz),
            };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;

            // 原版粒子 shader 在新版 Unity 内置名带 Legacy 前缀；
            // 找不到时退 Sprites/Default（同样支持顶点色/纹理 alpha），最后才用 Unlit/Transparent。
            Shader shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Mobile/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            var mat = shader != null ? new Material(shader) : null;
            var tex = OriginalResLoader.LoadTexture(n.mat.tex);
            Color tint = n.mat.tint != null && n.mat.tint.Length >= 4
                ? new Color(n.mat.tint[0], n.mat.tint[1], n.mat.tint[2], n.mat.tint[3])
                : Color.white;
            float alpha = tint.a;
            int frames = FrameCountOf(tex);
            if (mat != null)
            {
                if (tex != null) mat.mainTexture = tex;
                // 原版 tint 同时决定亮度与透明度：忽略 RGB 会把 0.5 灰的刀光渲染成纯白
                if (mat.HasProperty("_TintColor")) mat.SetColor("_TintColor", tint);
                if (mat.HasProperty("_Color")) mat.color = tint;
                if (frames > 1) mat.mainTextureScale = new Vector2(1f, 1f / frames);
            }

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            // 贴图缺失时整块面片会变成纯白大块，直接隐藏比渲染白块更接近"无表现"
            if (tex == null) mr.enabled = false;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var rend = new RendRef
            {
                Path = n.n, Renderer = mr, Mat = mat, AlphaBase = alpha, TintBase = tint, Frames = frames,
            };
            var player = go.GetComponentInParent<OriginalFxPlayer>();
            if (player != null) player._rends.Add(rend);
        }

        /// <summary>
        /// VFX_Data 系列是「多帧纵向排列」图集（单帧 32px 高）：不裁 UV 会把整张序列一次画出来，
        /// 视觉上就是一堆灰色碎片。按帧数返回，播放时纵向滚帧。
        /// </summary>
        private static int FrameCountOf(Texture2D tex)
        {
            if (tex == null || !tex.name.StartsWith("VFX_Data") || tex.height <= VfxFrameHeight) return 1;
            return Mathf.Max(1, tex.height / VfxFrameHeight);
        }

        private void Init(OriginalResLoader.OFx fx)
        {
            _fx = fx;
            _anim = fx.anim;
            // BuildRenderer 在子节点构建期间无法拿到本组件，这里补挂接
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!_rends.Exists(r => r.Renderer == mr))
                {
                    var mat = mr.sharedMaterial;
                    var tex = mat != null ? mat.mainTexture as Texture2D : null;
                    _rends.Add(new RendRef
                    {
                        Path = mr.gameObject.name,
                        Renderer = mr,
                        Mat = mat,
                        AlphaBase = mat != null && mat.HasProperty("_TintColor") ? mat.GetColor("_TintColor").a : 1f,
                        TintBase = mat != null && mat.HasProperty("_TintColor") ? mat.GetColor("_TintColor") : Color.white,
                        Frames = FrameCountOf(tex),
                    });
                }
            }
            // 组件在挂接前已 OnEnable 播过一帧（此时 rends 为空），补一次首帧采样
            ApplyAt(0f);
        }

        private void OnEnable()
        {
            Play();
        }

        public void Play()
        {
            _time = 0f;
            _playing = true;
            foreach (var r in _rends)
            {
                if (r.Renderer != null) r.Renderer.enabled = true;
            }
            ApplyAt(0f);
        }

        /// <summary>测试辅助：直接推进到末帧并收尾（非循环）。</summary>
        public void SimulateToEnd()
        {
            if (_anim == null) return;
            _time = _anim.duration;
            _playing = false;
            ApplyAt(_time);
            foreach (var r in _rends)
            {
                if (r.Renderer != null) r.Renderer.enabled = false;
            }
        }

        private void Update()
        {
            if (!_playing || _anim == null) return;
            _time += Time.deltaTime;
            if (_time >= _anim.duration)
            {
                if (_anim.loop)
                {
                    _time %= _anim.duration;
                }
                else
                {
                    _time = _anim.duration;
                    _playing = false;
                }
            }
            ApplyAt(_time);
            if (!_playing)
            {
                foreach (var r in _rends)
                {
                    if (r.Renderer != null) r.Renderer.enabled = false;
                }
            }
        }

        /// <summary>按导出顺序采样材质动画通道：ch[1]/ch[2]=UV 偏移，ch[4]=透明度。</summary>
        private void ApplyAt(float time)
        {
            if (_anim == null || _anim.tracks == null) return;

            var byPath = new Dictionary<string, List<OriginalResLoader.OAnimChannel>>();
            foreach (var track in _anim.tracks)
            {
                if (track == null || track.ch == null || string.IsNullOrEmpty(track.p)) continue;
                if (!byPath.TryGetValue(track.p, out var list))
                {
                    list = new List<OriginalResLoader.OAnimChannel>();
                    byPath[track.p] = list;
                }
                list.AddRange(track.ch);
            }

            foreach (var r in _rends)
            {
                if (r.Mat == null) continue;

                // 纵向帧序列：按播放进度换帧（贴图行从上到下为动画顺序，UV 原点在左下）
                if (r.Frames > 1)
                {
                    float dur = _anim != null ? _anim.duration : 0f;
                    int frame = dur > 0.001f
                        ? Mathf.Clamp((int)(time / dur * r.Frames), 0, r.Frames - 1) : 0;
                    r.Mat.mainTextureOffset = new Vector2(0f, (r.Frames - 1 - frame) / (float)r.Frames);
                    continue;
                }

                if (!byPath.TryGetValue(r.Path, out var chans) || chans.Count < 5)
                {
                    // 无可用材质动画通道时，至少做末段淡出，避免特效到期瞬间整块消失
                    if (_anim != null && !_anim.loop && _anim.duration > 0.05f)
                    {
                        float p = Mathf.Clamp01(time / _anim.duration);
                        float fade = p < 0.75f ? 1f : Mathf.Clamp01((1f - p) / 0.25f);
                        Color c = new Color(r.TintBase.r, r.TintBase.g, r.TintBase.b, r.AlphaBase * fade);
                        if (r.Mat.HasProperty("_TintColor")) r.Mat.SetColor("_TintColor", c);
                        if (r.Mat.HasProperty("_Color")) r.Mat.color = c;
                    }
                    continue;
                }
                float uvx = OriginalResLoader.SampleChannel(chans[1], time);
                float uvy = OriginalResLoader.SampleChannel(chans[2], time);
                float alpha = OriginalResLoader.SampleChannel(chans[4], time) * r.AlphaBase;
                Color tint = new Color(r.TintBase.r, r.TintBase.g, r.TintBase.b, Mathf.Clamp01(alpha));
                if (r.Mat.HasProperty("_TintColor")) r.Mat.SetColor("_TintColor", tint);
                if (r.Mat.HasProperty("_Color")) r.Mat.color = tint;
                if (r.Mat.mainTexture != null)
                    r.Mat.mainTextureOffset = new Vector2(uvx, uvy);
            }
        }
    }
}
