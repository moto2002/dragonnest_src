using UnityEngine;
using NewFramework.Audio;
using NewFramework.Effect;

namespace NewFramework.Combat.Presentation
{
    /// <summary>
    /// 程序化演示资源（P9-4.11）：不依赖美术资源也能在 Play 中
    /// 「可见 + 可听」地验证技能表现链路。
    ///
    /// 生成一次性发光球特效模板与正弦衰减音效，注册进 FxService / AudioService；
    /// 资源缺失的正式项目仍走各自的加载与告警逻辑，不受影响。
    /// </summary>
    public static class XProceduralPresentationAssets
    {
        public const string DemoFxKey = "Fx/DemoSlash";
        public const string DemoAudioKey = "SFX/DemoSlash";

        private static bool _ensured;

        public static void Ensure()
        {
            if (_ensured) return;
            _ensured = true;

            RegisterFx();
            RegisterAudio();
        }

        private static void RegisterFx()
        {
            var prefab = new GameObject("DemoSlashFx");
            prefab.SetActive(false);
            Object.DontDestroyOnLoad(prefab);

            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Glow";
            sphere.transform.SetParent(prefab.transform, false);
            sphere.transform.localPosition = Vector3.zero;
            sphere.transform.localScale = Vector3.one * 0.35f;

            Collider collider = sphere.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);

            Renderer renderer = sphere.GetComponent<Renderer>();
            if (renderer != null)
            {
                Shader shader = Shader.Find("Unlit/Color");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader != null)
                {
                    var mat = new Material(shader)
                    {
                        color = new Color(0.35f, 0.9f, 1f, 1f),
                    };
                    renderer.material = mat;
                }
            }

            FxService.singleton.RegisterTemplate(DemoFxKey, prefab);
        }

        private static void RegisterAudio()
        {
            const int rate = 44100;
            const float duration = 0.14f;
            int samples = Mathf.Max(1, Mathf.RoundToInt(rate * duration));
            var data = new float[samples];

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)rate;
                float envelope = Mathf.Exp(-20f * t);
                data[i] = Mathf.Sin(2f * Mathf.PI * 880f * t) * envelope * 0.35f;
            }

            AudioClip clip = AudioClip.Create("DemoSlash", samples, 1, rate, false);
            clip.SetData(data, 0);
            AudioService.singleton.RegisterClip(DemoAudioKey, clip);
        }
    }
}
