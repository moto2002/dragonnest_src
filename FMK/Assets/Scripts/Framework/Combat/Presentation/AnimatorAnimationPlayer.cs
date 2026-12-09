using System.Collections.Generic;
using UnityEngine;
using NewFramework.Core;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// 动画实现（P9-4.11，P9-4 表现层修复）：
    ///   - 有 Animator / Controller / 同名状态时优先播真实动画；
    ///   - 缺少动画资源时不再只告警：自动创建程序化角色并播放可见的
    ///     待机呼吸、移动起伏、技能挥砍、受击抖动/后仰；
    ///   - 速度由 <see cref="XAnimationAlignment"/> 计算，技能动作可随时对齐时间轴。
    /// </summary>
    public sealed class AnimatorAnimationPlayer : MonoBehaviour, IXAnimationPlayer
    {
        public Animator Animator;

        /// <summary>缺少动画资源时是否启用程序化动画降级（默认开启）。</summary>
        public bool ProceduralFallback = true;

        private enum ProcState
        {
            None = 0,
            Idle,
            Move,
            Skill,
            BeHit,
        }

        private readonly HashSet<string> _warned = new HashSet<string>();
        private string _currentClip;
        private bool _playing;

        private Transform _procRoot;
        private Transform _procSwordPivot;
        private Material _procBodyMaterial;
        private Color _procBodyBaseColor = new Color(0.2f, 0.55f, 1f);
        private ProcState _procState = ProcState.None;
        private float _procTime;
        private float _procDuration;
        private bool _fallbackLogged;

        public string CurrentClip => this._currentClip;

        public bool IsPlaying
        {
            get
            {
                if (!this._playing) return false;
                if (this.UsingProcedural) return this._procRoot != null;
                return this.Animator != null && this.Animator.isActiveAndEnabled;
            }
        }

        public float Speed { get; private set; } = 1f;

        /// <summary>是否正走程序化动画降级。</summary>
        public bool UsingProcedural { get; private set; }

        /// <summary>是否已创建程序化角色（可见性测试用）。</summary>
        public bool HasProceduralVisual => _procRoot != null;

        /// <summary>程序化挥砍角度（-180..180，测试用）。</summary>
        public float ProceduralSwordAngle
        {
            get { return _procSwordPivot != null ? NormalizeAngle(_procSwordPivot.localEulerAngles.z) : 0f; }
        }

        /// <summary>程序化角色相对挂点的本地偏移（测试用）。</summary>
        public Vector3 ProceduralLocalPosition => _procRoot != null ? _procRoot.localPosition : Vector3.zero;

        private void Awake()
        {
            if (this.Animator == null) this.Animator = this.GetComponent<Animator>();

            // 没有真实动画资源时，战斗开始即可看到待机角色
            if (!this.CanUseAnimator("Idle") && this.ProceduralFallback)
                this.BeginProcedural("Idle", 0f, 1f);
        }

        // ============================================================
        //  播放
        // ============================================================

        public bool Play(string clip, float fade = 0.1f, float speed = 1f)
        {
            return this.PlayAt(clip, 0f, speed);
        }

        public bool PlayAt(string clip, float normalizedTime, float speed = 1f)
        {
            if (string.IsNullOrEmpty(clip))
            {
                this.WarnOnce("[AnimatorAnimationPlayer] 剪辑名为空");
                return false;
            }

            this.Speed = speed > 0f ? speed : 1f;

            if (this.CanUseAnimator(clip))
            {
                this.UsingProcedural = false;
                this._procState = ProcState.None;
                if (_procRoot != null) _procRoot.gameObject.SetActive(false);

                int hash = Animator.StringToHash(clip);
                this.Animator.speed = this.Speed;
                this.Animator.Play(hash, 0, Mathf.Clamp01(normalizedTime));
                this._currentClip = clip;
                this._playing = true;
                return true;
            }

            if (this.ProceduralFallback)
            {
                this.BeginProcedural(clip, normalizedTime, this.Speed);
                return true;
            }

            // 关闭降级时保持旧行为：只告警，不抛异常
            if (this.Animator == null) this.WarnOnce("[AnimatorAnimationPlayer] 缺少 Animator 组件");
            else if (this.Animator.runtimeAnimatorController == null) this.WarnOnce("[AnimatorAnimationPlayer] 缺少 AnimatorController");
            else this.WarnOnce("[AnimatorAnimationPlayer] 缺少动画状态: " + clip);
            return false;
        }

        public void SetSpeed(float speed)
        {
            this.Speed = speed > 0f ? speed : 1f;
            if (this.Animator != null) this.Animator.speed = this.Speed;
        }

        public void Stop()
        {
            this._playing = false;
            this._currentClip = null;
            this.UsingProcedural = false;
            this._procState = ProcState.None;
            this._procTime = 0f;

            if (this.Animator != null) this.Animator.speed = 0f;
            if (_procRoot != null) this.ResetProceduralPose();
        }

        // ============================================================
        //  程序化动画降级
        // ============================================================

        private bool CanUseAnimator(string clip)
        {
            if (this.Animator == null) return false;
            if (this.Animator.runtimeAnimatorController == null) return false;
            return this.Animator.HasState(0, Animator.StringToHash(clip));
        }

        private void BeginProcedural(string clip, float normalizedTime, float speed)
        {
            this.EnsureProceduralVisual();
            if (_procRoot == null) return;

            _procRoot.gameObject.SetActive(true);
            this.UsingProcedural = true;
            this._currentClip = clip;
            this._playing = true;

            _procState = Classify(clip);
            _procTime = Mathf.Clamp01(normalizedTime) * 0.45f;
            _procDuration = _procState == ProcState.BeHit ? 0.3f : 0.45f;

            if (_procState == ProcState.Idle || _procState == ProcState.Move)
                _procDuration = 0f;

            if (!_fallbackLogged)
            {
                _fallbackLogged = true;
                XDebug.singleton.AddLog("[AnimatorAnimationPlayer] 无动画资源，启用程序化动画降级: ", clip);
            }
        }

        private static ProcState Classify(string clip)
        {
            if (clip == "Idle") return ProcState.Idle;
            if (clip == "Move") return ProcState.Move;
            if (clip.StartsWith("Hit")) return ProcState.BeHit;
            return ProcState.Skill;
        }

        /// <summary>每帧推进程序化动画（Update 与测试共用）。</summary>
        public void TickProcedural(float deltaTime)
        {
            if (!this._playing || !this.UsingProcedural || _procRoot == null) return;

            _procTime += deltaTime * Mathf.Max(0.01f, this.Speed);

            switch (_procState)
            {
                case ProcState.Idle:
                    this.ApplyIdle(_procTime);
                    break;
                case ProcState.Move:
                    this.ApplyMove(_procTime);
                    break;
                case ProcState.Skill:
                    this.ApplySkill(Mathf.Clamp01(_procTime / _procDuration));
                    if (_procDuration > 0f && _procTime >= _procDuration)
                    {
                        _procState = ProcState.Idle;
                        _procTime = 0f;
                    }
                    break;
                case ProcState.BeHit:
                    this.ApplyBeHit(Mathf.Clamp01(_procTime / _procDuration));
                    if (_procTime >= _procDuration)
                    {
                        _procState = ProcState.Idle;
                        _procTime = 0f;
                    }
                    break;
            }
        }

        private void Update()
        {
            this.TickProcedural(Time.deltaTime);
        }

        private void ApplyIdle(float t)
        {
            float breathe = Mathf.Sin(t * 2.2f);

            _procRoot.localPosition = new Vector3(0f, 0.02f * breathe, 0f);
            _procRoot.localRotation = Quaternion.Euler(0f, 0f, 1.2f * breathe);
            if (_procSwordPivot != null)
                _procSwordPivot.localEulerAngles = new Vector3(0f, 0f, -25f + 6f * breathe);
            this.SetBodyColor(_procBodyBaseColor);
        }

        private void ApplyMove(float t)
        {
            float bob = Mathf.Abs(Mathf.Sin(t * 9f)) * 0.14f;

            _procRoot.localPosition = new Vector3(0f, bob, 0f);
            _procRoot.localRotation = Quaternion.Euler(8f, 0f, 0f);
            if (_procSwordPivot != null)
                _procSwordPivot.localEulerAngles = new Vector3(0f, 0f, -60f + Mathf.Sin(t * 9f) * 12f);
            this.SetBodyColor(_procBodyBaseColor);
        }

        private void ApplySkill(float p)
        {
            float lunge = Mathf.Sin(p * Mathf.PI);
            _procRoot.localPosition = new Vector3(0f, lunge * 0.06f, lunge * 0.35f);
            _procRoot.localRotation = Quaternion.Euler(6f * lunge, Mathf.Sin(p * Mathf.PI * 2f) * 10f, 0f);

            if (_procSwordPivot != null)
            {
                float angle;
                if (p < 0.35f) angle = Mathf.Lerp(-30f, -90f, p / 0.35f);
                else if (p < 0.6f) angle = Mathf.Lerp(-90f, 110f, (p - 0.35f) / 0.25f);
                else angle = Mathf.Lerp(110f, -20f, (p - 0.6f) / 0.4f);

                _procSwordPivot.localEulerAngles = new Vector3(0f, 0f, angle);
            }

            this.SetBodyColor(_procBodyBaseColor);
        }

        private void ApplyBeHit(float p)
        {
            float decay = 1f - p;
            _procRoot.localPosition = new Vector3(
                Mathf.Sin(p * Mathf.PI * 10f) * 0.12f * decay,
                0f,
                -0.16f * decay);
            _procRoot.localRotation = Quaternion.Euler(-14f * decay, 0f, 8f * decay);
            if (_procSwordPivot != null)
                _procSwordPivot.localEulerAngles = new Vector3(0f, 0f, -40f * decay);

            this.SetBodyColor(Color.Lerp(Color.white, _procBodyBaseColor, p));
        }

        private void ResetProceduralPose()
        {
            if (_procRoot == null) return;

            _procRoot.localPosition = Vector3.zero;
            _procRoot.localRotation = Quaternion.identity;
            if (_procSwordPivot != null)
                _procSwordPivot.localEulerAngles = new Vector3(0f, 0f, -25f);
            this.SetBodyColor(_procBodyBaseColor);
        }

        private void SetBodyColor(Color color)
        {
            if (_procBodyMaterial == null) return;
            if (_procBodyMaterial.HasProperty("_Color")) _procBodyMaterial.color = color;
        }

        /// <summary>创建程序化角色：身体 + 头 + 右手武器，保证降级后仍然可见。</summary>
        private void EnsureProceduralVisual()
        {
            if (_procRoot != null) return;

            var rootGo = new GameObject("ProceduralVisual");
            _procRoot = rootGo.transform;
            _procRoot.SetParent(this.transform, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(_procRoot, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            _procBodyMaterial = this.CreateMaterial(_procBodyBaseColor);
            Renderer bodyRenderer = body.GetComponent<Renderer>();
            if (bodyRenderer != null && _procBodyMaterial != null)
                bodyRenderer.sharedMaterial = _procBodyMaterial;

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            Object.Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(_procRoot, false);
            head.transform.localPosition = new Vector3(0f, 1.95f, 0f);
            head.transform.localScale = Vector3.one * 0.5f;
            Renderer headRenderer = head.GetComponent<Renderer>();
            if (headRenderer != null)
            {
                Material headMaterial = this.CreateMaterial(new Color(1f, 0.82f, 0.65f));
                if (headMaterial != null) headRenderer.sharedMaterial = headMaterial;
            }

            var pivotGo = new GameObject("RightHand");
            _procSwordPivot = pivotGo.transform;
            _procSwordPivot.SetParent(_procRoot, false);
            _procSwordPivot.localPosition = new Vector3(0.45f, 1.35f, 0.15f);
            _procSwordPivot.localEulerAngles = new Vector3(0f, 0f, -25f);

            GameObject sword = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sword.name = "Sword";
            Object.Destroy(sword.GetComponent<Collider>());
            sword.transform.SetParent(_procSwordPivot, false);
            sword.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            sword.transform.localScale = new Vector3(0.12f, 0.9f, 0.12f);
            Renderer swordRenderer = sword.GetComponent<Renderer>();
            if (swordRenderer != null)
            {
                Material swordMaterial = this.CreateMaterial(new Color(0.85f, 0.9f, 0.95f));
                if (swordMaterial != null) swordRenderer.sharedMaterial = swordMaterial;
            }
        }

        private Material CreateMaterial(Color color)
        {
            Shader shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            var material = new Material(shader);
            if (material.HasProperty("_Color")) material.color = color;
            return material;
        }

        private static float NormalizeAngle(float angle)
        {
            angle %= 360f;
            if (angle > 180f) angle -= 360f;
            return angle;
        }

        private void WarnOnce(string message)
        {
            if (!this._warned.Add(message)) return;
            XDebug.singleton.AddWarningLog(message);
        }
    }
}
