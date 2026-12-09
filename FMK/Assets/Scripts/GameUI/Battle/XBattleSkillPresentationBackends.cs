using System;
using NewFramework.Audio;
using NewFramework.Combat.Presentation;
using NewFramework.Effect;
using NewFramework.Platform;

namespace GameUI.Battle
{
    /// <summary>
    /// 技能表现后端组合根（P1-4）：把框架单例服务装配成
    /// <see cref="XSkillPresentationBackends"/> 注入表现层。
    ///
    /// 表现层（NewFramework.Combat.Presentation）因此不再直接依赖
    /// FxService/AudioService/XCameraEffectService/XWarningService，单例装配只发生在这里。
    /// </summary>
    public static class XBattleSkillPresentationBackends
    {
        public static XSkillPresentationBackends Create()
        {
            return new XSkillPresentationBackends
            {
                FxPlay = (key, parent, offset, scale, duration, followTarget, followRotation) =>
                    FxService.singleton.Play(key, parent, offset, scale, duration, followTarget, followRotation),
                FxStop = handle =>
                {
                    if (handle != null) FxService.singleton.Stop(handle);
                },
                AudioPlay = (key, channel, worldPos, spatial) =>
                {
                    AudioService svc = AudioService.singleton;
                    AudioCategory category = ToCategory(channel);
                    if (spatial)
                        svc.PlayOneShot(key, new Vector3(worldPos.x, worldPos.y, worldPos.z), category);
                    else
                        svc.PlayOneShot2D(key, category);
                },
                WarningPlay = (data, origin, forward) => XWarningService.singleton.Play(data, origin, forward),
                CameraPlay = (data, origin, forward) => XCameraEffectService.singleton.Play(data, origin, forward),
                PostProcessPlay = data =>
                {
                    if (data == null) return;
                    XCameraEffectService.singleton.PlayPostProcess(data.Effect, data.Duration, data.Strength);
                },
                SolidCurtainPlay = duration => XCameraEffectService.singleton.PlaySolidCurtain(duration),
            };
        }

        /// <summary>原版技能音效通道均归 SFX（与旧 XSkillPresentationSink 映射一致）。</summary>
        private static AudioCategory ToCategory(AudioChannel channel)
        {
            return AudioCategory.SFX;
        }
    }
}
