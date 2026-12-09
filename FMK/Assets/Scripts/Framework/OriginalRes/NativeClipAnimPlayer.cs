using System.Collections.Generic;
using UnityEngine;

namespace NewFramework.OriginalRes
{
    /// <summary>
    /// P10-5 原生 clip 播放器：用 P10-2 生成的 AnimationClip + AnimatorController
    /// （Assets/Generated/OriginalRes）在 Animator 上播放骨骼动画，实现与
    /// <see cref="OriginalAnimPlayer"/>（JSON 轨道采样）等价的 IXClipAnimPlayer 接口。
    ///
    /// 说明：
    ///   - 实测 Animator 在无 Avatar 时按层级路径泛型绑定曲线即可驱动骨骼；
    ///   - 循环由 clip 的 AnimationClipSettings.loopTime（导入时按 .oanim loop 写入）决定；
    ///   - 状态名 == clip.name，与运行时 json clip 名一致，可直接互换。
    /// 通过 NativeResProvider 创建；缺控制器/状态时返回 false，上层回退 JSON 链。
    /// </summary>
    public sealed class NativeClipAnimPlayer : MonoBehaviour, IXClipAnimPlayer
    {
        public Animator Animator;

        private readonly Dictionary<string, float> _lengths = new Dictionary<string, float>();
        private string _current;
        private bool _playing;
        private float _speed = 1f;

        public bool IsPlaying
        {
            get
            {
                if (!_playing || this.Animator == null) return false;
                AnimatorStateInfo st = this.Animator.GetCurrentAnimatorStateInfo(0);
                if (st.loop) return true;
                return st.normalizedTime < 1f;
            }
        }

        public float Speed => _speed;

        public float Duration
        {
            get
            {
                if (string.IsNullOrEmpty(_current)) return 0f;
                float d;
                return _lengths.TryGetValue(_current, out d) ? d : 0f;
            }
        }

        private void Awake()
        {
            if (this.Animator == null) this.Animator = this.GetComponent<Animator>();
            this.BuildIndex();
        }

        /// <summary>缓存控制器内各 clip 的时长（供技能时间对齐）。</summary>
        public void BuildIndex()
        {
            _lengths.Clear();
            if (this.Animator == null) return;
            this.Animator.applyRootMotion = false;
            RuntimeAnimatorController rac = this.Animator.runtimeAnimatorController;
            if (rac == null) return;
            AnimationClip[] clips = rac.animationClips;
            if (clips == null) return;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) _lengths[clips[i].name] = clips[i].length;
            }
        }

        public bool HasClip(string clip)
        {
            if (string.IsNullOrEmpty(clip) || this.Animator == null) return false;
            if (this.Animator.runtimeAnimatorController == null) return false;
            return this.Animator.HasState(0, Animator.StringToHash(clip));
        }

        public bool Play(string clip, bool loop = false, float speed = 1f)
        {
            if (!this.HasClip(clip)) return false;
            _current = clip;
            _playing = true;
            _speed = speed > 0f ? speed : 1f;
            this.Animator.speed = _speed;
            this.Animator.Play(Animator.StringToHash(clip), 0, 0f);
            return true;
        }

        public bool PlayAt(string clip, float normalizedTime, float speed = 1f)
        {
            if (!this.HasClip(clip)) return false;
            _current = clip;
            _playing = true;
            _speed = speed > 0f ? speed : 1f;
            this.Animator.speed = _speed;
            this.Animator.Play(Animator.StringToHash(clip), 0, Mathf.Clamp01(normalizedTime));
            return true;
        }

        public void SetSpeed(float speed)
        {
            _speed = speed > 0f ? speed : 1f;
            if (this.Animator != null) this.Animator.speed = _speed;
        }

        public void Stop()
        {
            _playing = false;
            _current = null;
            if (this.Animator != null) this.Animator.speed = 0f;
        }
    }
}
