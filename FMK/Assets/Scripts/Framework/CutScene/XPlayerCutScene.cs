using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using NewFramework.Core;

namespace NewFramework.CutScene
{
    /// <summary>
    /// 过场动画片段库：把动画名解析成 AnimationClip。
    /// 优先查注册表（运行时构建/热更资源），回退 Resources.Load。
    /// </summary>
    public static class XCutSceneClipLibrary
    {
        private static readonly Dictionary<string, AnimationClip> _clips =
            new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);

        public static void Register(string name, AnimationClip clip)
        {
            if (string.IsNullOrEmpty(name) || clip == null) return;
            _clips[name] = clip;
        }

        public static AnimationClip Resolve(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (_clips.TryGetValue(name, out AnimationClip clip) && clip != null) return clip;

            clip = Resources.Load<AnimationClip>(name);
            if (clip != null) _clips[name] = clip;
            return clip;
        }

        public static void Clear() => _clips.Clear();
    }

    /// <summary>
    /// 玩家过场播放器（原版 XPlayerDataClip → Timeline 的映射）。
    ///
    /// 把 Clip1..Clip5 依次排到一条 AnimationTrack 上，生成 TimelineAsset，
    /// 绑定到玩家身上的 Animator，并把玩家放到 AppearX/Y/Z 出生点后播放。
    /// 不依赖预制 Timeline 资产，运行时即可构建。
    /// </summary>
    public sealed class XPlayerCutScene : MonoBehaviour
    {
        [Tooltip("单段动画缺失 length 时的兜底时长（秒）")]
        public float FallbackClipDuration = 1f;

        [Tooltip("播放时把播放器根节点移动到 AppearX/Y/Z")]
        public bool ApplyAppearPosition = true;

        public PlayableDirector Director { get; private set; }
        public XPlayerDataClip CurrentData { get; private set; }
        public int LastClipCount { get; private set; }

        private TimelineAsset _timeline;

        private void Awake()
        {
            EnsureDirector();
        }

        /// <summary>
        /// 构建 Timeline（纯函数，另有 out 参数返回 Track 与有效段数，便于自测）。
        /// 未解析到的动画段跳过，不抛异常。
        /// </summary>
        public static TimelineAsset BuildTimeline(XPlayerDataClip data,
                                                  Func<string, AnimationClip> resolver,
                                                  float fallbackDuration,
                                                  out AnimationTrack track,
                                                  out int clipCount)
        {
            track = null;
            clipCount = 0;

            if (data == null || resolver == null) return null;

            TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            timeline.name = "P9PlayerCutScene";
            track = timeline.CreateTrack<AnimationTrack>(null, "Player");

            double cursor = 0d;
            string[] names = data.GetClipNames();
            for (int i = 0; i < names.Length; i++)
            {
                AnimationClip clip = resolver(names[i]);
                if (clip == null) continue;

                TimelineClip timelineClip = track.CreateClip(clip);
                timelineClip.start = cursor;
                double duration = clip.length > 0f ? clip.length : Mathf.Max(0.01f, fallbackDuration);
                timelineClip.duration = duration;
                cursor += duration;
                clipCount++;
            }

            return timeline;
        }

        /// <summary>构建并播放玩家过场；返回 false 表示数据为空或没有可用动画。</summary>
        public bool Play(XPlayerDataClip data, Transform playerRoot,
                         Func<string, AnimationClip> resolver = null)
        {
            if (data == null || playerRoot == null)
            {
                XDebug.singleton.AddWarningLog("[XPlayerCutScene] 数据或玩家根节点为空");
                return false;
            }

            Stop();
            ReleaseTimeline();
            EnsureDirector();

            CurrentData = data;
            if (ApplyAppearPosition) playerRoot.position = data.AppearPosition;

            Func<string, AnimationClip> resolve = resolver ?? XCutSceneClipLibrary.Resolve;
            TimelineAsset timeline = BuildTimeline(data, resolve, FallbackClipDuration,
                                                   out AnimationTrack track, out int clipCount);
            LastClipCount = clipCount;

            if (timeline == null || clipCount == 0)
            {
                if (timeline != null) Destroy(timeline);
                XDebug.singleton.AddWarningLog("[XPlayerCutScene] 没有可用动画片段");
                return false;
            }

            _timeline = timeline;
            Director.playableAsset = timeline;

            Animator animator = playerRoot.GetComponent<Animator>();
            if (animator == null) animator = playerRoot.gameObject.AddComponent<Animator>();
            if (track != null) Director.SetGenericBinding(track, animator);

            Director.time = 0d;
            Director.Play();

            XDebug.singleton.AddLog("[XPlayerCutScene] 播放: clips=", clipCount.ToString(),
                                    " duration=", timeline.duration.ToString("F2"),
                                    " appear=", data.AppearPosition.ToString());
            return true;
        }

        public void Stop()
        {
            if (Director != null && Director.state == PlayState.Playing) Director.Stop();
        }

        private void EnsureDirector()
        {
            if (Director != null) return;
            Director = GetComponent<PlayableDirector>();
            if (Director == null) Director = gameObject.AddComponent<PlayableDirector>();
            Director.playOnAwake = false;
        }

        private void ReleaseTimeline()
        {
            if (Director != null) Director.playableAsset = null;
            if (_timeline != null)
            {
                Destroy(_timeline);
                _timeline = null;
            }
        }

        private void OnDestroy()
        {
            Stop();
            ReleaseTimeline();
        }
    }
}
