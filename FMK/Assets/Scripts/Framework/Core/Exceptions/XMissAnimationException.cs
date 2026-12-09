using System;

namespace NewFramework.Core
{
    /// <summary>期望的 AnimationClip 在 AnimatorController / AssetBundle 里没找到。</summary>
    [Serializable]
    public class XMissAnimationException : XException
    {
        public XMissAnimationException() : base("animation clip is missing") { }
        public XMissAnimationException(string clipName) : base($"animation clip '{clipName}' is missing") { }
    }
}
