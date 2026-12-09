using System.Collections.Generic;
using UnityEngine;
using NewFramework.Combat.Presentation;
using NewFramework.Core;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版动画 clip（.oanim.json）骨骼采样播放器。
    ///
    /// 数据来源：tools/extract_original_assets.py --anim 从 Unity 4.7 APK 的
    /// AnimationClip(m_MuscleClip) 离线解码导出；本组件在运行期按轨道采样
    /// local pos/rot/scale 并写回骨骼 Transform。
    ///
    /// 对应原版：Animation 组件 + Legacy clip 播放链路（精简重建版）。
    /// 找不到 clip 时静默不动，上层保留程序化降级（P9-4.11）。
    /// </summary>
    public class OriginalAnimPlayer : MonoBehaviour, IXClipAnimPlayer
    {
        private OriginalResLoader.OAnim _anim;
        private readonly List<BoundTrack> _tracks = new List<BoundTrack>();
        private float _time;
        private bool _playing;
        private bool _loopOverride;
        private float _speed = 1f;

        private class BoundTrack
        {
            public OriginalResLoader.OAnimTrack track;
            public Transform target;
            public Quaternion lastRot = Quaternion.identity;
            public bool rotInit;

            /// <summary>切 clip 时的起始姿态（用于短时混合，避免硬切跳变）。</summary>
            public Quaternion startRot;
            public Vector3 startPos;
            public bool startValid;
        }

        /// <summary>clip 切换时的姿态混合时长（秒）。</summary>
        private const float BlendDuration = 0.12f;
        private float _blendRemaining;

        /// <summary>当前 clip 是否在正常播放。</summary>
        public bool IsPlaying => _playing;

        /// <summary>当前 clip 总时长（未播放为 0）。</summary>
        public float Duration => _anim != null ? _anim.duration : 0f;

        /// <summary>播放速度倍率。</summary>
        public float Speed => _speed;

        public float NormalizedTime =>
            (_anim == null || _time <= 0f) ? 0f : Mathf.Clamp01(_time / _anim.duration);

        /// <summary>播放动画。clip 缺失时返回 false（不做任何事）。</summary>
        public bool Play(string clipName, bool loop = false, float speed = 1f)
        {
            var anim = OriginalResLoader.LoadAnim(clipName);
            if (anim == null || anim.tracks == null) return false;
            _anim = anim;
            _loopOverride = loop;
            _speed = speed > 0f ? speed : 1f;
            _time = 0f;
            BindTracks();
            _blendRemaining = BlendDuration;
            _playing = true;
            return true;
        }

        /// <summary>clip 数据是否存在（P10-5 接口实现）。</summary>
        public bool HasClip(string clip)
        {
            return !string.IsNullOrEmpty(clip) && OriginalResLoader.AnimExists(clip);
        }

        /// <summary>从归一化时间点播放（P10-5 接口实现）。</summary>
        public bool PlayAt(string clip, float normalizedTime, float speed = 1f)
        {
            if (!Play(clip, false, speed)) return false;
            SetTime(Mathf.Clamp01(normalizedTime) * Duration);
            return true;
        }

        public void SetSpeed(float speed)
        {
            if (speed > 0f) _speed = speed;
        }

        /// <summary>跳到指定时间（秒，自动钳制）并立即采样一帧（PlayAt 相位对齐用）。</summary>
        public void SetTime(float time)
        {
            if (_anim == null) return;
            _time = Mathf.Clamp(time, 0f, _anim.duration);
            ApplyAt(_time);
        }

        public void Stop()
        {
            _playing = false;
        }

        /// <summary>已记录过"轨道缺失"日志的 clip，避免切技能时反复刷屏。</summary>
        private static readonly HashSet<string> _loggedMissingTracks = new HashSet<string>();

        private void BindTracks()
        {
            _tracks.Clear();
            if (_anim == null) return;
            var root = transform;

            // 优先用 BuildModel 写入的 TOS 路径标记精确解析
            var pathMap = new Dictionary<string, Transform>();
            var tags = root.GetComponentsInChildren<OriginalBonePath>(true);
            for (int i = 0; i < tags.Length; i++)
            {
                if (!string.IsNullOrEmpty(tags[i].Path) && !pathMap.ContainsKey(tags[i].Path))
                {
                    pathMap[tags[i].Path] = tags[i].transform;
                }
            }

            // clip 与模型 rig 不一致时会有一部分轨道用不上（如弓手 56 骨骼细节骨、跨职业 clip），
            // 计数后一次性记日志，便于排查"某些骨骼没动"的原因。
            int unresolved = 0;
            int missingBone = 0;
            foreach (var t in _anim.tracks)
            {
                if (t == null || t.ch == null || t.ch.Length == 0) continue;
                // p 为 null 表示导出时没能解析出绑定路径（骨骼 hash 不在该模型的 TOS 里）。
                // 这类轨道必须跳过：否则会被当成"根节点轨道"写回模型根，把角色缩放/位置改坏。
                if (t.p == null)
                {
                    unresolved++;
                    continue;
                }
                Transform target;
                if (t.p.Length == 0)
                {
                    target = root; // 空路径 = 模型根节点
                }
                else if (!pathMap.TryGetValue(t.p, out target))
                {
                    // 退化：TOS 路径相对 Avatar 根，模型里根骨骼可能命名为 Root
                    target = root.Find(t.p);
                    if (target == null)
                    {
                        target = root.Find("Root/" + t.p);
                    }
                    if (target == null)
                    {
                        target = FindByName(root, t.p);
                    }
                }
                if (target == null)
                {
                    missingBone++;
                    continue;
                }
                _tracks.Add(new BoundTrack
                {
                    track = t,
                    target = target,
                    startRot = target.localRotation,
                    startPos = target.localPosition,
                    startValid = true,
                });
            }

            if ((unresolved > 0 || missingBone > 0) && _loggedMissingTracks.Add(_anim.name))
            {
                XDebug.singleton.AddLog("[动画] " + _anim.name + " 轨道跳过：未解析 " + unresolved
                                        + " 条，模型无此骨骼 " + missingBone + " 条，已绑定 " + _tracks.Count + " 条");
            }
        }

        private static Transform FindByName(Transform root, string path)
        {
            var segs = path.Split('/');
            var lastName = segs[segs.Length - 1];
            var children = root.GetComponentsInChildren<Transform>(true);
            foreach (var c in children)
            {
                if (c.name == lastName) return c;
            }
            return null;
        }

        private void Update()
        {
            if (!_playing || _anim == null || _tracks.Count == 0) return;
            float dt = Time.deltaTime * _speed;
            _time += dt;
            float dur = _anim.duration;
            bool loop = _loopOverride || _anim.loop;
            if (loop)
            {
                _time %= dur;
            }
            else if (_time >= dur)
            {
                _time = dur;
                _playing = false;
            }
            if (_blendRemaining > 0f) _blendRemaining = Mathf.Max(0f, _blendRemaining - Time.deltaTime);
            ApplyAt(_time, 1f - _blendRemaining / BlendDuration);
        }

        /// <summary>按时间采样并写回骨骼（供 Update 与测试直接调用；不做混合，立即到位）。</summary>
        public void ApplyAt(float time)
        {
            this.ApplyAt(time, 1f);
        }

        /// <summary>采样并写回骨骼，blendAlpha&lt;1 时从切 clip 前姿态平滑过渡。</summary>
        private void ApplyAt(float time, float blendAlpha)
        {
            float blend = Mathf.Clamp01(blendAlpha);
            if (_anim != null && !(_loopOverride || _anim.loop) && time >= _anim.duration)
            {
                _playing = false; // 非循环动画自然结束
            }
            for (int i = 0; i < _tracks.Count; i++)
            {
                var bt = _tracks[i];
                var t = bt.track;
                if (t.a == 2)
                {
                    // 四元数 xyzw；分量独立采样后归一，帧间做符号连续处理避免翻面
                    var q = new Quaternion(
                        OriginalResLoader.SampleChannel(GetCh(t, 0), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 1), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 2), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 3), time));
                    if (q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w > 1e-8f)
                    {
                        q = Quaternion.Normalize(q);
                        if (bt.rotInit && Quaternion.Dot(bt.lastRot, q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                        bt.lastRot = q;
                        bt.rotInit = true;
                        if (bt.startValid && blend < 1f)
                            q = Quaternion.Slerp(bt.startRot, q, blend);
                        bt.target.localRotation = q;
                    }
                }
                else if (t.a == 1)
                {
                    var pos = new Vector3(
                        OriginalResLoader.SampleChannel(GetCh(t, 0), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 1), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 2), time));
                    if (bt.startValid && blend < 1f)
                        pos = Vector3.Lerp(bt.startPos, pos, blend);
                    bt.target.localPosition = pos;
                }
                else if (t.a == 3)
                {
                    bt.target.localScale = new Vector3(
                        OriginalResLoader.SampleChannel(GetCh(t, 0), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 1), time),
                        OriginalResLoader.SampleChannel(GetCh(t, 2), time));
                }
            }
        }

        private static OriginalResLoader.OAnimChannel GetCh(OriginalResLoader.OAnimTrack t, int i)
        {
            return (i < t.ch.Length) ? t.ch[i] : null;
        }
    }

    /// <summary>
    /// OriginalAnimPlayer 的 IXAnimationPlayer 适配器（P9-4.33）：
    /// 玩家表现层（XAnimationStateController）经此驱动 oanim 骨骼采样播放器。
    /// ClipMap 把业务指令名（技能段 Command 等）映射为原版 clip 名，无映射按原名播放；
    /// 映射/加载失败返回 false，上层程序化降级照常。
    /// </summary>
    public sealed class OriginalAnimPlayerAdapter : IXAnimationPlayer
    {
        private readonly IXClipAnimPlayer _src;
        private readonly System.Func<string, string> _clipMap;

        public string CurrentClip { get; private set; }

        public bool IsPlaying => _src != null && _src.IsPlaying;

        public float Speed => _src != null ? _src.Speed : 1f;

        /// <summary>当前 clip 实际时长（供 PlaySkill 时间对齐），未知返回 0。</summary>
        public float CurrentClipDuration => _src != null ? _src.Duration : 0f;

        public OriginalAnimPlayerAdapter(IXClipAnimPlayer src, System.Func<string, string> clipMap = null)
        {
            this._src = src;
            this._clipMap = clipMap;
        }

        private string Map(string clip)
        {
            if (string.IsNullOrEmpty(clip)) return null;
            string mapped = _clipMap != null ? _clipMap(clip) : clip;
            return string.IsNullOrEmpty(mapped) ? clip : mapped;
        }

        public bool Play(string clip, float fade = 0.1f, float speed = 1f)
        {
            string mapped = Map(clip);
            if (_src == null || !_src.HasClip(mapped)) return false;
            CurrentClip = clip;
            return _src.Play(mapped, false, speed);
        }

        public bool PlayAt(string clip, float normalizedTime, float speed = 1f)
        {
            string mapped = Map(clip);
            if (_src == null || !_src.HasClip(mapped)) return false;
            CurrentClip = clip;
            return _src.PlayAt(mapped, normalizedTime, speed);
        }

        /// <summary>循环播放待机（业务侧兜底回待机用）。</summary>
        public bool PlayIdle(string idleClip)
        {
            return this.PlayLoop(idleClip);
        }

        /// <summary>循环播放任意动作 clip（跑动等移动循环用）。</summary>
        public bool PlayLoop(string clip)
        {
            string mapped = Map(clip);
            if (_src == null || !_src.HasClip(mapped)) return false;
            CurrentClip = clip;
            return _src.Play(mapped, true, 1f);
        }

        public void SetSpeed(float speed)
        {
            _src?.SetSpeed(speed);
        }

        public void Stop()
        {
            _src?.Stop();
            CurrentClip = null;
        }
    }
}
