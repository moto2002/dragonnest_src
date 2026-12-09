using NewFramework.Core;

namespace NewFramework.Platform
{
    /// <summary>
    /// FMOD Bus 音量控制抽象，对应原工程 XUtliPoolLib.IXFmodBus。
    /// </summary>
    public interface IXFmodBus : IXInterface
    {
        void SetBusVolume(string bus, float volume);
        void SetMainVolume(float volume);
        void SetBGMVolume(float volume);
        void SetSFXVolume(float volume);
        void PlayOneShot(string key, Vector3 pos);
        void StartEvent(string key);
        void StopEvent();
    }
}
