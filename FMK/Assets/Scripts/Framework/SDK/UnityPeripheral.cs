using System;
using UnityEngine;
using NewFramework.Core;
using NewFramework.Input;

namespace NewFramework.SDK
{
    /// <summary>
    /// 真实桌面手柄驱动（Unity 传统 Input Manager，Windows/macOS/Linux 通用）。
    ///
    /// 数据源：
    ///   - 连接检测：Input.GetJoystickNames（经 XInput 门面，可替换）
    ///   - 按键：KeyCode.JoystickButton0..7（A/B/X/Y/L1/R1/Back/Start）
    ///   - 左摇杆：Horizontal / Vertical（Unity 默认轴，键盘与手柄共用）
    ///   - 右摇杆/扳机/十字键：轴名可配置，未配置时跳过，避免 GetAxis 抛异常
    ///
    /// 无手柄时可用键盘兜底（WASD/方向键 + Space/LCtrl/Enter/Esc/Q/E/C/V），
    /// 保证 Editor 下也能走通同一条外设链路。
    /// </summary>
    public sealed class UnityPeripheral : PeripheralBase
    {
        // —— 可配置轴名（留空表示该轴不用）——
        public string HorizontalAxis = "Horizontal";
        public string VerticalAxis = "Vertical";
        public string RightHorizontalAxis = "";
        public string RightVerticalAxis = "";
        public string LeftTriggerAxis = "";
        public string RightTriggerAxis = "";
        public string DpadXAxis = "";
        public string DpadYAxis = "";

        private bool _axisErrorLogged;

        protected override void Poll(float deltaTime)
        {
            bool connected = XInput.GamepadCount > 0;
            SetConnected(connected);

            float lx = ReadAxis(HorizontalAxis);
            float ly = ReadAxis(VerticalAxis);
            float rx = ReadAxis(RightHorizontalAxis);
            float ry = ReadAxis(RightVerticalAxis);
            float l2 = ReadAxis(LeftTriggerAxis);
            float r2 = ReadAxis(RightTriggerAxis);

            bool a = JoyButton(0);
            bool b = JoyButton(1);
            bool x = JoyButton(2);
            bool y = JoyButton(3);
            bool l1 = JoyButton(4);
            bool r1 = JoyButton(5);
            bool back = JoyButton(6);
            bool start = JoyButton(7);

            bool up = false;
            bool down = false;
            bool left = false;
            bool right = false;
            float dpadX = ReadAxis(DpadXAxis);
            float dpadY = ReadAxis(DpadYAxis);
            if (dpadX < -0.5f) left = true;
            if (dpadX > 0.5f) right = true;
            if (dpadY < -0.5f) down = true;
            if (dpadY > 0.5f) up = true;

            // 无手柄时键盘兜底（Editor / 桌面无手柄联调）
            if (!connected && EnableKeyboardSimulation)
            {
                if (XInput.GetKey(KeyCode.A) || XInput.GetKey(KeyCode.LeftArrow)) lx -= 1f;
                if (XInput.GetKey(KeyCode.D) || XInput.GetKey(KeyCode.RightArrow)) lx += 1f;
                if (XInput.GetKey(KeyCode.S) || XInput.GetKey(KeyCode.DownArrow)) ly -= 1f;
                if (XInput.GetKey(KeyCode.W) || XInput.GetKey(KeyCode.UpArrow)) ly += 1f;

                a |= XInput.GetKey(KeyCode.Space);
                b |= XInput.GetKey(KeyCode.LeftControl);
                start |= XInput.GetKey(KeyCode.Return);
                back |= XInput.GetKey(KeyCode.Escape);
                l1 |= XInput.GetKey(KeyCode.Q);
                r1 |= XInput.GetKey(KeyCode.E);
                if (XInput.GetKey(KeyCode.C)) l2 = 1f;
                if (XInput.GetKey(KeyCode.V)) r2 = 1f;
            }

            SetStick(lx, ly, rx, ry);
            SetButton(PeripheralButton.A, a);
            SetButton(PeripheralButton.B, b);
            SetButton(PeripheralButton.X, x);
            SetButton(PeripheralButton.Y, y);
            SetButton(PeripheralButton.L1, l1);
            SetButton(PeripheralButton.R1, r1);
            SetButton(PeripheralButton.Back, back);
            SetButton(PeripheralButton.Start, start);
            SetButton(PeripheralButton.Up, up);
            SetButton(PeripheralButton.Down, down);
            SetButton(PeripheralButton.Left, left);
            SetButton(PeripheralButton.Right, right);
            SetTrigger(PeripheralButton.L2, l2);
            SetTrigger(PeripheralButton.R2, r2);
        }

        private static bool JoyButton(int index)
        {
            return XInput.GetKey((KeyCode)((int)KeyCode.JoystickButton0 + index));
        }

        private float ReadAxis(string axisName)
        {
            if (string.IsNullOrEmpty(axisName)) return 0f;

            try
            {
                return ClampAxis(XInput.GetAxisRaw(axisName));
            }
            catch (Exception ex)
            {
                if (!_axisErrorLogged)
                {
                    _axisErrorLogged = true;
                    XDebug.singleton.AddWarningLog(
                        "[UnityPeripheral] 轴未在 InputManager 配置: ", axisName, " (", ex.Message, ")");
                }
                return 0f;
            }
        }
    }
}
