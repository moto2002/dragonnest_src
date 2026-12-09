using NewFramework.Core;

namespace NewFramework.Platform
{
    /// <summary>
    /// FMOD 音效实例抽象，对应原工程 XUtliPoolLib.IXFmod。
    /// 依赖 AudioChannel 和 Vector3（已在本目录内定义以保持独立可编译）。
    /// </summary>
    public interface IXFmod : IXInterface
    {
        void StartEvent(string key, AudioChannel channel = AudioChannel.Action, bool stopPre = true, string para = "", float value = 0f);
        void Play(AudioChannel channel = AudioChannel.Action);
        void Stop(AudioChannel channel = AudioChannel.Action);
        bool IsPlaying(AudioChannel channel);
        void Destroy();
        void Update3DAttributes(Vector3 vec, AudioChannel channel = AudioChannel.Action);
        void PlayOneShot(string key, Vector3 pos);
    }
}
