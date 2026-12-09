namespace NewFramework.OriginalRes
{
    /// <summary>
    /// 原版 clip 播放抽象（P10-5）：玩家/敌人表现层只依赖此接口，
    /// 运行时可在两条实现间切换且互不影响：
    ///   - <see cref="OriginalAnimPlayer"/>：JSON 轨道（.oanim.json）骨骼采样，默认链；
    ///   - <see cref="NativeClipAnimPlayer"/>：原生 AnimationClip + Animator（P10-2 资产）。
    /// 找不到 clip 时返回 false，上层保留程序化/JSON 降级。
    /// </summary>
    public interface IXClipAnimPlayer
    {
        /// <summary>当前 clip 是否仍在播放（非循环播完返回 false）。</summary>
        bool IsPlaying { get; }

        /// <summary>当前播放速度倍率。</summary>
        float Speed { get; }

        /// <summary>当前 clip 总时长（未知返回 0）。</summary>
        float Duration { get; }

        /// <summary>指定 clip 是否可播（资源/状态存在）。</summary>
        bool HasClip(string clip);

        /// <summary>播放 clip（loop 对原生实现由 clip 的 loopTime 决定）。</summary>
        bool Play(string clip, bool loop = false, float speed = 1f);

        /// <summary>从归一化时间点开始播放（技能时间轴对齐，非循环）。</summary>
        bool PlayAt(string clip, float normalizedTime, float speed = 1f);

        void SetSpeed(float speed);

        void Stop();
    }
}
