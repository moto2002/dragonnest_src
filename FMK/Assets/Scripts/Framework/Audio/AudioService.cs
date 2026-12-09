using System;
using System.Collections.Generic;
using UnityEngine;
using NewFramework.AssetBundle;
using NewFramework.Core;
using NewFramework.Platform;

namespace NewFramework.Audio
{
    /// <summary>音效分类：影响音量总线（P9-5.6）。</summary>
    public enum AudioCategory
    {
        SFX = 0,
        Voice = 1,
        UI = 2,
    }

    /// <summary>
    /// 音频服务（平台服务收口）。实现 <see cref="IXFmodBus"/>，用 Unity AudioSource 提供：
    ///   1. BGM：单实例循环播放，StartEvent/StopEvent 控制；支持淡入淡出/交叉切换/闪避；
    ///   2. SFX：预建 AudioSource 池，PlayOneShot 支持 2D / 3D 定位与分类音量；
    ///   3. 音量总线：Master / BGM / SFX / Voice / UI，音量公式 Master × 分组；
    ///   4. AudioClip 缓存：已注册的优先，未注册的按 location 走 XResourceLoaderMgr 加载。
    ///
    /// 生命周期：Bootstrap 里 Init() 并注册进 InterfaceRegistry；OnDestroy 调 Shutdown()。
    /// 单例本身不是 MonoBehaviour，内部自建 DontDestroyOnLoad 根节点承载 AudioSource。
    /// </summary>
    public sealed class AudioService : Singleton<AudioService>, IXFmodBus
    {
        public const string BusMaster = "Master";
        public const string BusBGM = "BGM";
        public const string BusSFX = "SFX";
        public const string BusVoice = "Voice";
        public const string BusUI = "UI";

        private const string PrefMaster = "audio.master";
        private const string PrefBgm = "audio.bgm";
        private const string PrefSfx = "audio.sfx";
        private const string PrefVoice = "audio.voice";
        private const string PrefUi = "audio.ui";

        /// <summary>默认 SFX 并发声道数。</summary>
        public const int DefaultVoiceCount = 8;

        private GameObject _root;
        private AudioSource _bgm;
        private AudioSource _bgmB;
        private AudioSource[] _voices;
        private int _voiceCursor;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, AudioSource> _channelSources = new Dictionary<string, AudioSource>();
        private readonly Dictionary<string, float> _busVolumes = new Dictionary<string, float>();
        private readonly List<AudioLoopHandle> _loops = new List<AudioLoopHandle>();
        private string _currentBgmKey;

        // BGM 交叉淡入淡出
        private float _fadeElapsed;
        private float _fadeDuration;
        private AudioSource _fadeOld;
        private AudioSource _fadeNew;
        private string _fadeKey;
        private Action _fadeCallback;
        private uint _fadeTickId;

        // BGM 闪避
        private float _duckScale = 1f;
        private float _duckFrom;
        private float _duckTo;
        private float _duckElapsed;
        private float _duckDuration;
        private uint _duckTickId;

        // —— IXInterface（InterfaceRegistry 服务约定）——
        public bool Deprecated { get; set; }
        public void OnAttach() { }
        public void OnDetach() { }

        // ============================================================
        //  只读状态
        // ============================================================

        public float MasterVolume { get; private set; } = 1f;
        public float BGMVolume { get; private set; } = 1f;
        public float SFXVolume { get; private set; } = 1f;
        public float VoiceVolume { get; private set; } = 1f;
        public float UIVolume { get; private set; } = 1f;

        /// <summary>当前 BGM 闪避系数（1=不闪避）。</summary>
        public float DuckScale => _duckScale;

        /// <summary>是否正在 BGM 淡入淡出（含淡出）。</summary>
        public bool IsBgmFading => _fadeTickId != 0;

        /// <summary>最近一次 SFX 的实际输出音量（排查/自测用）。</summary>
        public float LastSfxVolume { get; private set; }

        /// <summary>最近一次 SFX 的分类。</summary>
        public AudioCategory LastCategory { get; private set; }

        /// <summary>最近一次按通道播放的通道名（原版 AudioChannel；常规 SFX 为 null）。</summary>
        public string LastChannel { get; private set; }

        /// <summary>已创建的通道音源数（排查/自测用）。</summary>
        public int ChannelSourceCount => _channelSources.Count;

        public bool IsInitialized => _root != null;
        public bool IsBgmPlaying => _bgm != null && _bgm.isPlaying && !string.IsNullOrEmpty(_currentBgmKey);
        public string CurrentBgm => _currentBgmKey;

        /// <summary>当前正在发声的 SFX 声道数。</summary>
        public int ActiveVoiceCount
        {
            get
            {
                if (_voices == null) return 0;
                int n = 0;
                for (int i = 0; i < _voices.Length; i++)
                    if (_voices[i] != null && _voices[i].isPlaying) n++;
                return n;
            }
        }

        /// <summary>当前持续型 3D 音源数量。</summary>
        public int ActiveLoopCount => _loops.Count;

        // ============================================================
        //  生命周期
        // ============================================================

        public override bool Init()
        {
            Init(DefaultVoiceCount);
            return true;
        }

        public void Init(int voiceCount)
        {
            if (_root != null) return;

            _root = new GameObject("[AudioService]");
            UnityEngine.Object.DontDestroyOnLoad(_root);

            _bgm = CreateSource("BGM", loop: true, spatialBlend: 0f);
            _bgmB = CreateSource("BGM_B", loop: true, spatialBlend: 0f);

            int count = Mathf.Max(1, voiceCount);
            _voices = new AudioSource[count];
            for (int i = 0; i < count; i++)
                _voices[i] = CreateSource("SFX_" + i, loop: false, spatialBlend: 0f);

            ApplyBgmVolumes();
            XDebug.singleton.AddLog("[AudioService] Init voices=", count.ToString());
        }

        public override void Uninit() => Shutdown();

        public void Shutdown()
        {
            CancelBgmFade();
            CancelDuckFade();
            StopAllLoops();
            StopBgm();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            _bgm = null;
            _bgmB = null;
            _voices = null;
            _channelSources.Clear();
            _clips.Clear();
            _voiceCursor = 0;
        }

        private AudioSource CreateSource(string name, bool loop, float spatialBlend)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = spatialBlend;
            return source;
        }

        // ============================================================
        //  Clip 注册 / 解析
        // ============================================================

        /// <summary>注册已持有的 AudioClip（测试、动态加载、内置音效）。</summary>
        public void RegisterClip(string key, AudioClip clip)
        {
            if (string.IsNullOrEmpty(key) || clip == null) return;
            _clips[key] = clip;
        }

        public void UnregisterClip(string key)
        {
            if (!string.IsNullOrEmpty(key)) _clips.Remove(key);
        }

        /// <summary>
        /// 资源模块（P5-2 调用方改注入样板）：默认进程实例，组合根（P6）接管后可注入替换。
        /// </summary>
        private NewFramework.Resource.IResourceModule _resources = NewFramework.Resource.XResourceModule.Default;

        /// <summary>注入资源模块（组合根/测试用）。</summary>
        public void SetResourceModule(NewFramework.Resource.IResourceModule module)
        {
            if (module != null) _resources = module;
        }

        /// <summary>释放所有已加载 clip 的模块持有（P5-2：经 IResourceModule）。</summary>
        public void ClearCache()
        {
            foreach (var kv in _clips)
                _resources.Release(kv.Key);
            _clips.Clear();
        }

        private AudioClip ResolveClip(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;

            if (_clips.TryGetValue(key, out AudioClip clip) && clip != null) return clip;

            // P5-2：模块层引用计数合并——同 key 多次解析只向底层加载一次
            clip = _resources.Acquire(key, typeof(AudioClip)) as AudioClip;
            if (clip != null)
            {
                _clips[key] = clip;
                return clip;
            }

            XDebug.singleton.AddWarningLog("[AudioService] 找不到音频: ", key);
            return null;
        }

        // ============================================================
        //  BGM
        // ============================================================

        /// <summary>IXFmodBus.StartEvent：开始播放 BGM（同名正在播放则忽略）。</summary>
        public void StartEvent(string key) => StartBgm(key);

        /// <summary>IXFmodBus.StopEvent：停止 BGM。</summary>
        public void StopEvent() => StopBgm();

        public bool StartBgm(string key, bool loop = true)
        {
            if (_bgm == null)
            {
                XDebug.singleton.AddWarningLog("[AudioService] 未 Init，忽略 StartBgm: ", key);
                return false;
            }

            AudioClip clip = ResolveClip(key);
            if (clip == null) return false;

            if (_currentBgmKey == key && _bgm.isPlaying && !IsBgmFading) return true;

            CompleteBgmFadeImmediately();
            _bgmB.Stop();
            _bgmB.clip = null;

            _bgm.Stop();
            _bgm.clip = clip;
            _bgm.loop = loop;
            ApplyBgmVolumes();
            _bgm.Play();
            _currentBgmKey = key;
            return true;
        }

        public void StopBgm()
        {
            CancelBgmFade();
            if (_bgm != null)
            {
                _bgm.Stop();
                _bgm.clip = null;
            }
            if (_bgmB != null)
            {
                _bgmB.Stop();
                _bgmB.clip = null;
            }
            _currentBgmKey = null;
        }

        /// <summary>
        /// 交叉淡入淡出切 BGM：新曲从 0 升到总线音量，旧曲反向降到 0 后销毁引用。
        /// duration≤0 退化为瞬时切换。
        /// </summary>
        public bool CrossFadeBgm(string key, float duration, bool loop = true, Action onDone = null)
        {
            if (_bgm == null)
            {
                XDebug.singleton.AddWarningLog("[AudioService] 未 Init，忽略 CrossFadeBgm: ", key);
                onDone?.Invoke();
                return false;
            }

            AudioClip clip = ResolveClip(key);
            if (clip == null)
            {
                onDone?.Invoke();
                return false;
            }

            if (duration <= 0f)
            {
                bool ok = StartBgm(key, loop);
                onDone?.Invoke();
                return ok;
            }

            CompleteBgmFadeImmediately();

            if (_currentBgmKey == key && _bgm.isPlaying) return true;

            AudioSource oldSource = _bgm;
            AudioSource newSource = _bgmB;
            _bgmB = oldSource;
            _bgm = newSource;

            newSource.Stop();
            newSource.clip = clip;
            newSource.loop = loop;
            newSource.volume = 0f;
            newSource.Play();
            _currentBgmKey = key;

            _fadeOld = oldSource;
            _fadeNew = newSource;
            _fadeKey = key;
            _fadeCallback = onDone;
            _fadeElapsed = 0f;
            _fadeDuration = duration;
            _fadeTickId = TickManager.singleton.Register(TickBgmFade);

            XDebug.singleton.AddLog("[AudioService] CrossFadeBgm: ", key, " duration=", duration.ToString("F2"));
            return true;
        }

        /// <summary>当前 BGM 淡出并停止；duration≤0 立即停止。</summary>
        public void FadeOutBgm(float duration, Action onDone = null)
        {
            if (_bgm == null || !_bgm.isPlaying)
            {
                StopBgm();
                onDone?.Invoke();
                return;
            }

            CompleteBgmFadeImmediately();

            if (duration <= 0f)
            {
                StopBgm();
                onDone?.Invoke();
                return;
            }

            AudioSource oldSource = _bgm;
            oldSource.volume = BaseBgmVolume;
            _fadeOld = oldSource;
            _fadeNew = null;
            _fadeKey = null;
            _currentBgmKey = null;
            _fadeCallback = onDone;
            _fadeElapsed = 0f;
            _fadeDuration = duration;
            _fadeTickId = TickManager.singleton.Register(TickBgmFade);

            XDebug.singleton.AddLog("[AudioService] FadeOutBgm duration=", duration.ToString("F2"));
        }

        private void TickBgmFade(float dt)
        {
            if (_fadeOld == null && _fadeNew == null)
            {
                CancelBgmFade();
                return;
            }

            _fadeElapsed += dt;
            float t = _fadeDuration <= 0f ? 1f : Mathf.Clamp01(_fadeElapsed / _fadeDuration);
            float baseVolume = BaseBgmVolume;

            if (_fadeOld != null) _fadeOld.volume = baseVolume * (1f - t);
            if (_fadeNew != null) _fadeNew.volume = baseVolume * t;

            if (t >= 1f) FinishBgmFade();
        }

        private void FinishBgmFade()
        {
            if (_fadeTickId != 0)
            {
                TickManager.singleton.Unregister(_fadeTickId);
                _fadeTickId = 0;
            }

            if (_fadeOld != null)
            {
                _fadeOld.Stop();
                _fadeOld.clip = null;
            }

            if (_fadeNew != null)
            {
                _fadeNew.volume = BaseBgmVolume;
                _currentBgmKey = _fadeKey;
            }
            else
            {
                _currentBgmKey = null;
            }

            Action callback = _fadeCallback;
            _fadeOld = null;
            _fadeNew = null;
            _fadeKey = null;
            _fadeCallback = null;
            _fadeDuration = 0f;
            _fadeElapsed = 0f;

            callback?.Invoke();
        }

        /// <summary>把进行中的淡入淡出立即收尾（切换/停止前调用，避免双声道残留）。</summary>
        private void CompleteBgmFadeImmediately()
        {
            if (_fadeTickId != 0) FinishBgmFade();
        }

        private void CancelBgmFade()
        {
            if (_fadeTickId != 0)
            {
                TickManager.singleton.Unregister(_fadeTickId);
                _fadeTickId = 0;
            }
            _fadeOld = null;
            _fadeNew = null;
            _fadeKey = null;
            _fadeCallback = null;
            _fadeDuration = 0f;
            _fadeElapsed = 0f;
        }

        // ============================================================
        //  SFX
        // ============================================================

        /// <summary>IXFmodBus.PlayOneShot：3D 定位一次性音效（SFX 分类）。</summary>
        public void PlayOneShot(string key, NewFramework.Platform.Vector3 pos)
        {
            PlayOneShot(key, pos, AudioCategory.SFX);
        }

        /// <summary>3D 定位一次性音效，可指定分类。</summary>
        public void PlayOneShot(string key, NewFramework.Platform.Vector3 pos, AudioCategory category)
        {
            PlayOneShot(key, pos, category, 1f);
        }

        /// <summary>3D 定位一次性音效，可指定分类与音量系数。</summary>
        public void PlayOneShot(string key, NewFramework.Platform.Vector3 pos,
                                AudioCategory category, float volumeScale)
        {
            AudioClip clip = ResolveClip(key);
            if (clip == null) return;
            PlayOneShotInternal(clip, new UnityEngine.Vector3(pos.x, pos.y, pos.z), category, volumeScale);
        }

        /// <summary>2D 一次性音效（SFX 分类）。</summary>
        public void PlayOneShot2D(string key)
        {
            PlayOneShot2D(key, AudioCategory.SFX);
        }

        public void PlayOneShot2D(string key, AudioCategory category)
        {
            PlayOneShot2D(key, category, 1f);
        }

        public void PlayOneShot2D(string key, AudioCategory category, float volumeScale)
        {
            AudioClip clip = ResolveClip(key);
            if (clip == null) return;
            PlayOneShotInternal(clip, null, category, volumeScale);
        }

        /// <summary>直接播放已持有的 clip（避免再次按 key 解析）。</summary>
        public void PlayClip2D(AudioClip clip)
        {
            PlayClip2D(clip, AudioCategory.SFX, 1f);
        }

        public void PlayClip2D(AudioClip clip, AudioCategory category, float volumeScale = 1f)
        {
            if (clip != null) PlayOneShotInternal(clip, null, category, volumeScale);
        }

        // ============================================================
        //  通道 2D 音源（对齐原版 XFmod：每个 AudioChannel 一个 emitter）
        // ============================================================

        /// <summary>
        /// 按通道播放 2D 一次性音效：同通道再次播放会停掉上一条
        /// （原版 XFmod.StartEvent 默认 stopPre=true，Skill / SkillCombine / Behit 各占一个 emitter）。
        /// </summary>
        public void PlayOneShot2DOnChannel(string key, string channel,
                                           AudioCategory category = AudioCategory.SFX, float volumeScale = 1f)
        {
            AudioClip clip = ResolveClip(key);
            if (clip != null) PlayClip2DOnChannel(clip, channel, category, volumeScale);
        }

        /// <summary>直接以 AudioClip 按通道播放（已持有 clip 的调用方/测试）。</summary>
        public void PlayClip2DOnChannel(AudioClip clip, string channel,
                                        AudioCategory category = AudioCategory.SFX, float volumeScale = 1f)
        {
            if (clip == null) return;

            AudioSource source = this.GetChannelSource(channel);
            if (source == null)
            {
                // 未初始化：退回普通 SFX 池
                PlayClip2D(clip, category, volumeScale);
                return;
            }

            source.Stop();
            source.clip = clip;
            source.spatialBlend = 0f;
            source.volume = MasterVolume * GetCategoryVolume(category) * Mathf.Clamp01(volumeScale);
            LastSfxVolume = source.volume;
            LastCategory = category;
            LastChannel = string.IsNullOrEmpty(channel) ? "Default" : channel;
            source.Play();
        }

        private AudioSource GetChannelSource(string channel)
        {
            if (_root == null) return null;

            string key = string.IsNullOrEmpty(channel) ? "Default" : channel;
            if (_channelSources.TryGetValue(key, out AudioSource source) && source != null) return source;

            source = this.CreateSource("Channel_" + key, loop: false, spatialBlend: 0f);
            _channelSources[key] = source;
            return source;
        }

        private void PlayOneShotInternal(AudioClip clip, UnityEngine.Vector3? position,
                                         AudioCategory category, float volumeScale)
        {
            if (_voices == null || _voices.Length == 0) return;

            AudioSource source = FindVoice();
            source.Stop();
            source.clip = clip;
            source.volume = MasterVolume * GetCategoryVolume(category) * Mathf.Clamp01(volumeScale);
            LastSfxVolume = source.volume;
            LastCategory = category;

            if (position.HasValue)
            {
                source.transform.position = position.Value;
                source.spatialBlend = 1f;
            }
            else
            {
                source.spatialBlend = 0f;
            }

            source.Play();
        }

        private AudioSource FindVoice()
        {
            for (int i = 0; i < _voices.Length; i++)
                if (!_voices[i].isPlaying) return _voices[i];

            // 全忙：轮转覆盖最早的一个
            AudioSource fallback = _voices[_voiceCursor % _voices.Length];
            _voiceCursor = (_voiceCursor + 1) % _voices.Length;
            return fallback;
        }

        // ============================================================
        //  持续型 3D 音源（跟随目标）
        // ============================================================

        /// <summary>
        /// 播放循环 3D 音效，并跟随 target（offset 为世界偏移）。
        /// target 为空时固定在原点，可用于区域环境音。
        /// </summary>
        public AudioLoopHandle PlayLoop3D(string key, Transform target,
                                          NewFramework.Platform.Vector3 offset,
                                          float volumeScale = 1f)
        {
            if (_root == null)
            {
                XDebug.singleton.AddWarningLog("[AudioService] 未 Init，忽略 PlayLoop3D: ", key);
                return null;
            }

            AudioClip clip = ResolveClip(key);
            if (clip == null) return null;

            var go = new GameObject("Loop3D_" + key);
            go.transform.SetParent(_root.transform, false);

            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.clip = clip;

            var handle = new AudioLoopHandle
            {
                Source = source,
                Target = target,
                Offset = new UnityEngine.Vector3(offset.x, offset.y, offset.z),
                VolumeScale = Mathf.Clamp01(volumeScale),
            };
            handle.ApplyVolume(MasterVolume, SFXVolume);

            if (target != null) source.transform.position = target.position + handle.Offset;

            handle.TickId = TickManager.singleton.Register(delegate (float dt) { FollowLoop(handle); }, 0);
            _loops.Add(handle);
            source.Play();
            return handle;
        }

        public void StopLoop(AudioLoopHandle handle)
        {
            if (handle == null || handle.Stopped) return;

            handle.Stopped = true;
            if (handle.TickId != 0)
            {
                TickManager.singleton.Unregister(handle.TickId);
                handle.TickId = 0;
            }

            if (handle.Source != null)
            {
                handle.Source.Stop();
                UnityEngine.Object.Destroy(handle.Source.gameObject);
            }
            handle.Source = null;
            _loops.Remove(handle);
        }

        public void StopAllLoops()
        {
            for (int i = _loops.Count - 1; i >= 0; i--) StopLoop(_loops[i]);
            _loops.Clear();
        }

        /// <summary>停止所有一次性 SFX 声道（切场景/销毁前调用）。</summary>
        public void StopAllSfx()
        {
            if (_voices == null) return;
            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i] == null) continue;
                _voices[i].Stop();
                _voices[i].clip = null;
            }
        }

        private void FollowLoop(AudioLoopHandle handle)
        {
            if (handle.Stopped || handle.Source == null) return;
            if (handle.Target == null) return;
            handle.Source.transform.position = handle.Target.position + handle.Offset;
        }

        private void RefreshLoopVolumes()
        {
            for (int i = 0; i < _loops.Count; i++) _loops[i].ApplyVolume(MasterVolume, SFXVolume);
        }

        // ============================================================
        //  音量总线
        // ============================================================

        /// <summary>BGM 实际输出音量（Master × BGM × 闪避）。</summary>
        private float BaseBgmVolume => MasterVolume * BGMVolume * _duckScale;

        public void SetMainVolume(float volume) => SetMasterVolume(volume);

        public void SetMasterVolume(float volume)
        {
            MasterVolume = Mathf.Clamp01(volume);
            _busVolumes[BusMaster] = MasterVolume;
            ApplyBgmVolumes();
            RefreshLoopVolumes();
        }

        public void SetBGMVolume(float volume)
        {
            BGMVolume = Mathf.Clamp01(volume);
            _busVolumes[BusBGM] = BGMVolume;
            ApplyBgmVolumes();
        }

        public void SetSFXVolume(float volume)
        {
            SFXVolume = Mathf.Clamp01(volume);
            _busVolumes[BusSFX] = SFXVolume;
            RefreshLoopVolumes();
        }

        public void SetVoiceVolume(float volume)
        {
            VoiceVolume = Mathf.Clamp01(volume);
            _busVolumes[BusVoice] = VoiceVolume;
        }

        public void SetUIVolume(float volume)
        {
            UIVolume = Mathf.Clamp01(volume);
            _busVolumes[BusUI] = UIVolume;
        }

        /// <summary>分类音量查询（与总线名一一对应）。</summary>
        public float GetCategoryVolume(AudioCategory category)
        {
            switch (category)
            {
                case AudioCategory.Voice: return VoiceVolume;
                case AudioCategory.UI: return UIVolume;
                default: return SFXVolume;
            }
        }

        public void SetCategoryVolume(AudioCategory category, float volume)
        {
            switch (category)
            {
                case AudioCategory.Voice: SetVoiceVolume(volume); break;
                case AudioCategory.UI: SetUIVolume(volume); break;
                default: SetSFXVolume(volume); break;
            }
        }

        /// <summary>按名字设置总线音量；未知总线只记录，供 GetBusVolume 查询。</summary>
        public void SetBusVolume(string bus, float volume)
        {
            if (string.IsNullOrEmpty(bus)) return;
            volume = Mathf.Clamp01(volume);
            _busVolumes[bus] = volume;

            switch (bus)
            {
                case BusMaster: SetMasterVolume(volume); break;
                case BusBGM: SetBGMVolume(volume); break;
                case BusSFX: SetSFXVolume(volume); break;
                case BusVoice: SetVoiceVolume(volume); break;
                case BusUI: SetUIVolume(volume); break;
            }
        }

        public float GetBusVolume(string bus)
        {
            if (string.IsNullOrEmpty(bus)) return 0f;
            return _busVolumes.TryGetValue(bus, out float v) ? v : 1f;
        }

        // ============================================================
        //  BGM 闪避（对白/过场时压低音乐）
        // ============================================================

        /// <summary>在 duration 秒内把 BGM 压到 baseVolume×scale。</summary>
        public void DuckBgm(float scale, float duration)
        {
            _duckFrom = _duckScale;
            _duckTo = Mathf.Clamp01(scale);
            _duckElapsed = 0f;
            _duckDuration = Mathf.Max(0f, duration);

            if (_duckDuration <= 0f)
            {
                _duckScale = _duckTo;
                ApplyBgmVolumes();
                return;
            }

            if (_duckTickId == 0) _duckTickId = TickManager.singleton.Register(TickDuck);
        }

        /// <summary>恢复 BGM 音量到 1。</summary>
        public void RestoreBgm(float duration) => DuckBgm(1f, duration);

        private void TickDuck(float dt)
        {
            _duckElapsed += dt;
            float t = _duckDuration <= 0f ? 1f : Mathf.Clamp01(_duckElapsed / _duckDuration);
            _duckScale = Mathf.Lerp(_duckFrom, _duckTo, t);
            ApplyBgmVolumes();

            if (t >= 1f) CancelDuckFade();
        }

        private void CancelDuckFade()
        {
            if (_duckTickId != 0)
            {
                TickManager.singleton.Unregister(_duckTickId);
                _duckTickId = 0;
            }
            _duckFrom = _duckScale;
            _duckTo = _duckScale;
            _duckDuration = 0f;
            _duckElapsed = 0f;
        }

        // ============================================================
        //  音量持久化
        // ============================================================

        public void SaveVolumes()
        {
            PlayerPrefs.SetFloat(PrefMaster, MasterVolume);
            PlayerPrefs.SetFloat(PrefBgm, BGMVolume);
            PlayerPrefs.SetFloat(PrefSfx, SFXVolume);
            PlayerPrefs.SetFloat(PrefVoice, VoiceVolume);
            PlayerPrefs.SetFloat(PrefUi, UIVolume);
            PlayerPrefs.Save();
        }

        public void LoadVolumes()
        {
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, MasterVolume));
            BGMVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefBgm, BGMVolume));
            SFXVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, SFXVolume));
            VoiceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefVoice, VoiceVolume));
            UIVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefUi, UIVolume));

            _busVolumes[BusMaster] = MasterVolume;
            _busVolumes[BusBGM] = BGMVolume;
            _busVolumes[BusSFX] = SFXVolume;
            _busVolumes[BusVoice] = VoiceVolume;
            _busVolumes[BusUI] = UIVolume;

            ApplyBgmVolumes();
            RefreshLoopVolumes();
            XDebug.singleton.AddLog("[AudioService] LoadVolumes master=", MasterVolume.ToString("F2"),
                                    " bgm=", BGMVolume.ToString("F2"),
                                    " sfx=", SFXVolume.ToString("F2"),
                                    " voice=", VoiceVolume.ToString("F2"),
                                    " ui=", UIVolume.ToString("F2"));
        }

        /// <summary>把 BGM 声道音量同步到总线；淡入淡出期间由 TickBgmFade 接管。</summary>
        private void ApplyBgmVolumes()
        {
            if (IsBgmFading) return;
            if (_bgm != null) _bgm.volume = BaseBgmVolume;
            if (_bgmB != null) _bgmB.volume = 0f;
        }
    }
}
