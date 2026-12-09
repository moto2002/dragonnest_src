using System;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>外设按键，命名对齐原工程 JoyyouInput.Joystick。</summary>
    public enum PeripheralButton
    {
        A,
        B,
        X,
        Y,
        L1,
        L2,
        R1,
        R2,
        Start,
        Back,
        Home,
        Help,
        Up,
        Down,
        Left,
        Right,
        OK,
        JL,
        JR,
        Menu,
    }

    /// <summary>摇杆二维坐标，范围约 [-1, 1]。</summary>
    public struct JoystickAxis
    {
        public float X;
        public float Y;

        public JoystickAxis(float x, float y)
        {
            X = x;
            Y = y;
        }

        public override string ToString()
        {
            return "(" + X.ToString("F2") + "," + Y.ToString("F2") + ")";
        }
    }

    /// <summary>
    /// 外设（手柄/摇杆/云游戏虚拟按键）抽象。
    ///
    /// 原生层把 "A:1;JLXY:0.5,-0.2" 这类消息通过 FeedMessage 送进来，
    /// 框架解析成统一的按键/摇杆状态；业务只读状态或订阅事件，
    /// 不关心消息来自蓝牙手柄、USB 手柄还是 SDK 透传。
    /// </summary>
    public interface IPeripheral : IXInterface
    {
        bool IsConnected { get; }
        JoystickAxis LeftStick { get; }
        JoystickAxis RightStick { get; }

        event Action<PeripheralButton, bool> OnButtonChanged;
        event Action<JoystickAxis, JoystickAxis> OnStickChanged;

        bool GetButton(PeripheralButton button);

        /// <summary>线性扳机值（L2/R2），0~1；其它键返回 0/1。</summary>
        float GetTrigger(PeripheralButton button);

        /// <summary>喂入原生外设消息，格式与原工程 Joystick.ParserPhysicMessage 一致。</summary>
        void FeedMessage(string message);

        /// <summary>清空所有按键/摇杆状态。</summary>
        void Reset();
    }
}
