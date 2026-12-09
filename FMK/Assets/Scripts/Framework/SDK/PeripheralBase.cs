using System;
using System.Globalization;
using NewFramework.Core;

namespace NewFramework.SDK
{
    /// <summary>
    /// 外设状态基类：统一维护按键/摇杆/扳机状态、原生消息解析与事件派发。
    ///
    /// 数据来源由子类决定：
    ///   - <see cref="UnityPeripheral"/>：桌面 Unity Input（真实 HID/XInput 手柄）；
    ///   - <see cref="NativePeripheral"/>：移动端 SDK 透传的 NotifyJoystick 消息；
    ///
    /// 解析格式与原工程 JoyyouInput.Joystick 一致："A:1;JLXY:0.5,-0.2;L2:0.8"。
    /// </summary>
    public abstract class PeripheralBase : IPeripheral
    {
        protected const float StickEpsilon = 0.001f;

        protected readonly object Gate = new object();
        private readonly bool[] _buttons = new bool[Enum.GetValues(typeof(PeripheralButton)).Length];

        private JoystickAxis _left;
        private JoystickAxis _right;
        private float _l2;
        private float _r2;

        private uint _tickId;

        /// <summary>无手柄时是否允许键盘兜底（仅桌面实现使用）。</summary>
        public bool EnableKeyboardSimulation;

        public bool Deprecated { get; set; }
        public bool IsConnected { get; protected set; } = true;

        public JoystickAxis LeftStick { get { lock (Gate) return _left; } }
        public JoystickAxis RightStick { get { lock (Gate) return _right; } }

        public event Action<PeripheralButton, bool> OnButtonChanged;
        public event Action<JoystickAxis, JoystickAxis> OnStickChanged;

        public virtual void OnAttach() => Start();
        public virtual void OnDetach() => Stop();

        // ============================================================
        //  生命周期
        // ============================================================

        public virtual void Start()
        {
            if (_tickId != 0) return;
            _tickId = TickManager.singleton.Register(delegate (float dt) { Poll(dt); }, 100);
            XDebug.singleton.AddLog("[" + GetType().Name + "] Start connected=", IsConnected.ToString(),
                " keyboardSim=", EnableKeyboardSimulation.ToString());
        }

        public virtual void Stop()
        {
            if (_tickId != 0)
            {
                TickManager.singleton.Unregister(_tickId);
                _tickId = 0;
            }
            Reset();
        }

        /// <summary>子类实现真实数据源轮询（每帧）。</summary>
        protected abstract void Poll(float deltaTime);

        public void SetConnected(bool connected)
        {
            if (IsConnected == connected) return;
            IsConnected = connected;
            if (!connected) Reset();
            XDebug.singleton.AddLog("[" + GetType().Name + "] ",
                connected ? "外设已连接" : "外设已断开");
        }

        // ============================================================
        //  读取
        // ============================================================

        public bool GetButton(PeripheralButton button)
        {
            if (button == PeripheralButton.L2) return _l2 > 0.5f;
            if (button == PeripheralButton.R2) return _r2 > 0.5f;

            lock (Gate)
            {
                int index = (int)button;
                return index >= 0 && index < _buttons.Length && _buttons[index];
            }
        }

        public float GetTrigger(PeripheralButton button)
        {
            switch (button)
            {
                case PeripheralButton.L2: return _l2;
                case PeripheralButton.R2: return _r2;
                default: return GetButton(button) ? 1f : 0f;
            }
        }

        // ============================================================
        //  原生消息
        // ============================================================

        public void FeedMessage(string message)
        {
            if (string.IsNullOrEmpty(message)) return;

            string[] segments = message.Split(';');
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i].Trim();
                if (segment.Length == 0) continue;

                int split = segment.IndexOf(':');
                if (split <= 0) continue;

                string key = segment.Substring(0, split).Trim().ToUpperInvariant();
                string value = segment.Substring(split + 1).Trim();
                ApplyToken(key, value);
            }
        }

        private void ApplyToken(string key, string value)
        {
            switch (key)
            {
                case "L2": SetTrigger(PeripheralButton.L2, ParseFloat(value, 0f)); return;
                case "R2": SetTrigger(PeripheralButton.R2, ParseFloat(value, 0f)); return;
                case "JLXY": SetStickByParts(value, true); return;
                case "JRXY": SetStickByParts(value, false); return;
            }

            PeripheralButton button;
            if (TryParseButton(key, out button))
            {
                SetButton(button, ParseInt(value) != 0);
            }
        }

        private static bool TryParseButton(string key, out PeripheralButton button)
        {
            switch (key)
            {
                case "A": button = PeripheralButton.A; return true;
                case "B": button = PeripheralButton.B; return true;
                case "X": button = PeripheralButton.X; return true;
                case "Y": button = PeripheralButton.Y; return true;
                case "L1": button = PeripheralButton.L1; return true;
                case "R1": button = PeripheralButton.R1; return true;
                case "START": button = PeripheralButton.Start; return true;
                case "BACK": button = PeripheralButton.Back; return true;
                case "HOME": button = PeripheralButton.Home; return true;
                case "HELP": button = PeripheralButton.Help; return true;
                case "UP": button = PeripheralButton.Up; return true;
                case "DOWN": button = PeripheralButton.Down; return true;
                case "LEFT": button = PeripheralButton.Left; return true;
                case "RIGHT": button = PeripheralButton.Right; return true;
                case "OK": button = PeripheralButton.OK; return true;
                case "JL": button = PeripheralButton.JL; return true;
                case "JR": button = PeripheralButton.JR; return true;
                case "MENU": button = PeripheralButton.Menu; return true;
                default: button = PeripheralButton.A; return false;
            }
        }

        private void SetStickByParts(string value, bool left)
        {
            string[] parts = value.Split(',');
            if (parts.Length < 2) return;

            float x = ParseFloat(parts[0], 0f);
            float y = ParseFloat(parts[1], 0f);
            if (left) SetStick(x, y, RightStick.X, RightStick.Y);
            else SetStick(LeftStick.X, LeftStick.Y, x, y);
        }

        // ============================================================
        //  状态写入 + 事件
        // ============================================================

        public void SetButton(PeripheralButton button, bool down)
        {
            if (button == PeripheralButton.L2) { SetTrigger(button, down ? 1f : 0f); return; }
            if (button == PeripheralButton.R2) { SetTrigger(button, down ? 1f : 0f); return; }

            bool changed;
            int index = (int)button;
            lock (Gate)
            {
                if (index < 0 || index >= _buttons.Length) return;
                changed = _buttons[index] != down;
                if (changed) _buttons[index] = down;
            }

            if (changed) RaiseButton(button, down);
        }

        public void SetTrigger(PeripheralButton button, float value)
        {
            float clamped = value < 0f ? 0f : (value > 1f ? 1f : value);
            bool wasDown = GetButton(button);
            bool nowDown = clamped > 0.5f;

            lock (Gate)
            {
                if (button == PeripheralButton.L2) _l2 = clamped;
                else if (button == PeripheralButton.R2) _r2 = clamped;
                else return;
            }

            if (wasDown != nowDown) RaiseButton(button, nowDown);
        }

        public void SetStick(float leftX, float leftY, float rightX, float rightY)
        {
            JoystickAxis left = new JoystickAxis(ClampAxis(leftX), ClampAxis(leftY));
            JoystickAxis right = new JoystickAxis(ClampAxis(rightX), ClampAxis(rightY));

            bool changed;
            lock (Gate)
            {
                changed = Math.Abs(_left.X - left.X) > StickEpsilon
                       || Math.Abs(_left.Y - left.Y) > StickEpsilon
                       || Math.Abs(_right.X - right.X) > StickEpsilon
                       || Math.Abs(_right.Y - right.Y) > StickEpsilon;

                _left = left;
                _right = right;
            }

            if (changed) RaiseStick(left, right);
        }

        public void Reset()
        {
            bool[] previous;
            lock (Gate)
            {
                previous = (bool[])_buttons.Clone();
                for (int i = 0; i < _buttons.Length; i++) _buttons[i] = false;
                _l2 = 0f;
                _r2 = 0f;
                _left = new JoystickAxis(0f, 0f);
                _right = new JoystickAxis(0f, 0f);
            }

            for (int i = 0; i < previous.Length; i++)
            {
                if (previous[i]) RaiseButton((PeripheralButton)i, false);
            }
            RaiseStick(new JoystickAxis(0f, 0f), new JoystickAxis(0f, 0f));
        }

        // ============================================================
        //  工具
        // ============================================================

        protected static float ParseFloat(string value, float fallback)
        {
            float result;
            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)) return result;
            return fallback;
        }

        private static int ParseInt(string value)
        {
            int result;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ? result : 0;
        }

        protected static float ClampAxis(float value)
        {
            return value < -1f ? -1f : (value > 1f ? 1f : value);
        }

        private void RaiseButton(PeripheralButton button, bool down)
        {
            try { OnButtonChanged?.Invoke(button, down); }
            catch (Exception ex) { XDebug.singleton.AddErrorLog("[" + GetType().Name + "] OnButtonChanged 异常: ", ex.Message); }
        }

        private void RaiseStick(JoystickAxis left, JoystickAxis right)
        {
            try { OnStickChanged?.Invoke(left, right); }
            catch (Exception ex) { XDebug.singleton.AddErrorLog("[" + GetType().Name + "] OnStickChanged 异常: ", ex.Message); }
        }
    }
}
