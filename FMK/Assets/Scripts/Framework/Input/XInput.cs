using System;
using UnityEngine;

namespace NewFramework.Input
{
    /// <summary>
    /// 输入服务收口（原版 XGameSirControl / JoyyouInput 的框架层抽象）。
    ///
    /// 目标：业务只依赖这一层，不直接散落 UnityEngine.Input。
    /// 所有读取都经过可替换的 Provider 委托——默认接 Unity 旧输入管理器（支持键鼠 + 手柄），
    /// 测试或接入自定义输入后端（新 Input System / 云游戏 / 回放）时替换 Provider 即可。
    /// </summary>
    public static class XInput
    {
        // ============================================================
        //  可替换数据源（默认 Unity Input）
        // ============================================================

        public static Func<string, float> AxisProvider = name => UnityEngine.Input.GetAxisRaw(name);
        public static Func<string, float> AxisSmoothProvider = name => UnityEngine.Input.GetAxis(name);
        public static Func<KeyCode, bool> KeyProvider = key => UnityEngine.Input.GetKey(key);
        public static Func<KeyCode, bool> KeyDownProvider = key => UnityEngine.Input.GetKeyDown(key);
        public static Func<KeyCode, bool> KeyUpProvider = key => UnityEngine.Input.GetKeyUp(key);
        public static Func<string[]> JoystickProvider = () => UnityEngine.Input.GetJoystickNames();
        public static Func<bool> AnyKeyDownProvider = () => UnityEngine.Input.anyKeyDown;

        /// <summary>恢复默认 Provider（Unity Input）。</summary>
        public static void ResetProviders()
        {
            AxisProvider = name => UnityEngine.Input.GetAxisRaw(name);
            AxisSmoothProvider = name => UnityEngine.Input.GetAxis(name);
            KeyProvider = key => UnityEngine.Input.GetKey(key);
            KeyDownProvider = key => UnityEngine.Input.GetKeyDown(key);
            KeyUpProvider = key => UnityEngine.Input.GetKeyUp(key);
            JoystickProvider = () => UnityEngine.Input.GetJoystickNames();
            AnyKeyDownProvider = () => UnityEngine.Input.anyKeyDown;
        }

        // ============================================================
        //  轴向
        // ============================================================

        /// <summary>移动轴：× Horizontal，Y Vertical（键盘 WASD/方向键与左摇杆都映射到这里）。</summary>
        public static Vector2 Move
        {
            get
            {
                float x = AxisProvider != null ? AxisProvider("Horizontal") : 0f;
                float y = AxisProvider != null ? AxisProvider("Vertical") : 0f;
                return new Vector2(x, y);
            }
        }

        /// <summary>视角轴：× Mouse X，Y Mouse Y（手柄右摇杆可在 InputManager 里映射同名轴）。</summary>
        public static Vector2 Look
        {
            get
            {
                float x = AxisProvider != null ? AxisProvider("Mouse X") : 0f;
                float y = AxisProvider != null ? AxisProvider("Mouse Y") : 0f;
                return new Vector2(x, y);
            }
        }

        public static float GetAxis(string name)
            => AxisSmoothProvider != null ? AxisSmoothProvider(name) : 0f;

        public static float GetAxisRaw(string name)
            => AxisProvider != null ? AxisProvider(name) : 0f;

        // ============================================================
        //  按键
        // ============================================================

        public static bool GetKey(KeyCode key) => KeyProvider != null && KeyProvider(key);
        public static bool GetKeyDown(KeyCode key) => KeyDownProvider != null && KeyDownProvider(key);
        public static bool GetKeyUp(KeyCode key) => KeyUpProvider != null && KeyUpProvider(key);
        public static bool AnyKeyDown => AnyKeyDownProvider != null && AnyKeyDownProvider();

        // ============================================================
        //  手柄
        // ============================================================

        /// <summary>是否检测到手柄（任一摇杆名称非空）。</summary>
        public static bool HasGamepad
        {
            get
            {
                string[] names = JoystickProvider?.Invoke();
                if (names == null) return false;
                for (int i = 0; i < names.Length; i++)
                    if (!string.IsNullOrEmpty(names[i])) return true;
                return false;
            }
        }

        /// <summary>手柄数量（未连接为 0）。</summary>
        public static int GamepadCount
        {
            get
            {
                string[] names = JoystickProvider?.Invoke();
                if (names == null) return 0;
                int n = 0;
                for (int i = 0; i < names.Length; i++)
                    if (!string.IsNullOrEmpty(names[i])) n++;
                return n;
            }
        }

        // ============================================================
        //  触摸
        // ============================================================

        public static int TouchCount => UnityEngine.Input.touchCount;

        public static Touch GetTouch(int index) => UnityEngine.Input.GetTouch(index);
    }
}
