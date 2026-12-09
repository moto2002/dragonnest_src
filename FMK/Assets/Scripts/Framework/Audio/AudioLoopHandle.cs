using UnityEngine;

namespace NewFramework.Audio
{
    /// <summary>
    /// 持续型 3D 音源句柄（循环音效，可跟随目标）。
    /// 由 <see cref="AudioService.PlayLoop3D"/> 创建，StopLoop 回收。
    /// </summary>
    public sealed class AudioLoopHandle
    {
        internal AudioSource Source;
        internal Transform Target;
        internal Vector3 Offset;
        internal float VolumeScale = 1f;
        internal uint TickId;
        internal bool Stopped;

        public bool IsPlaying => !Stopped && Source != null && Source.isPlaying;

        /// <summary>当前世界坐标。</summary>
        public Vector3 Position => Source != null ? Source.transform.position : Vector3.zero;

        /// <summary>是否绑定跟随目标。</summary>
        public bool IsFollowing => Target != null;

        internal void ApplyVolume(float master, float sfx)
        {
            if (Source != null) Source.volume = master * sfx * VolumeScale;
        }
    }
}
