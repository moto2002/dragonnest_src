using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NewFramework.Core;

namespace NewFramework.Version
{
    /// <summary>
    /// 版本服务器 TCP 拉取客户端。对应反编译工程 XUtliPoolLib.XFetchVersionNetwork。
    ///
    /// 协议（原版一致）：
    ///   服务端发一个包：[int32 小端 payload 长度][utf8 文本]
    ///   文本形如 "iosVersion|androidVersion|needCheckFlag"，由 XUpdater 解析成 _target_version。
    ///
    /// 与原版的差异：
    ///   原版 DetectPacket 直接调 XSingleton&lt;XUpdater&gt;.SetServerVersion（强耦合）；
    ///   这里改为 <see cref="OnServerVersion"/> 回调，回调发生在 Socket 接收线程，
    ///   订阅方必须自行切回主线程（XUpdater 用字段 + Update 轮询）。
    /// </summary>
    public sealed class XFetchVersionNetwork
    {
        public enum SocketState
        {
            State_Closed,
            State_Connecting,
            State_Connected,
        }

        private const int DefaultBufferSize = 512;

        private Socket _socket;
        private SocketState _state;
        private static byte[] _recvBuffer;
        private int _currRecvLen;

        private readonly AsyncCallback _recvCallback;
        private readonly AsyncCallback _connectCallback;

        /// <summary>累计接收字节数（原版静态诊断字段）。</summary>
        public static int TotalRecvBytes;

        /// <summary>收满一个完整版本包时触发，参数为包内 UTF8 文本。运行在接收线程。</summary>
        public Action<string> OnServerVersion;

        public XFetchVersionNetwork()
        {
            _socket = null;
            _state = SocketState.State_Closed;
            _recvBuffer = null;
            _currRecvLen = 0;
            _recvCallback = RecvCallback;
            _connectCallback = OnConnect;
        }

        /// <summary>
        /// 创建 Socket。dnsHostHint 用于决定 IPv4/IPv6（原版从登录服务器域名解析，失败退回 IPv4）。
        /// </summary>
        public bool Init(string dnsHostHint = null)
        {
            AddressFamily family = AddressFamily.InterNetwork;
            if (!string.IsNullOrEmpty(dnsHostHint))
            {
                try
                {
                    IPAddress[] addresses = Dns.GetHostAddresses(dnsHostHint);
                    if (addresses.Length > 0) family = addresses[0].AddressFamily;
                }
                catch (Exception ex)
                {
                    XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] DNS 解析失败，退回 IPv4: ", ex.Message);
                }
            }

            try
            {
                _state = SocketState.State_Closed;
                _socket = new Socket(family, SocketType.Stream, ProtocolType.Tcp);
                _socket.NoDelay = true;
                if (_recvBuffer == null) _recvBuffer = new byte[DefaultBufferSize];
                _currRecvLen = 0;
                return true;
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] new Socket 失败: ", ex.Message);
                return false;
            }
        }

        public void UnInit() => Close();

        public bool Connect(string host, int port)
        {
            try
            {
                _state = SocketState.State_Connecting;
                _socket.BeginConnect(host, port, _connectCallback, _socket);
                return true;
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] Connect 失败: ", host, ":", port.ToString(), " ", ex.Message);
                return false;
            }
        }

        public void Close()
        {
            _state = SocketState.State_Closed;
            if (_socket == null) return;
            try { _socket.Close(); }
            catch (Exception ex) { XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] Close: ", ex.Message); }
            _socket = null;
        }

        public Socket GetSocket() => _socket;

        public bool IsClosed() => _state == SocketState.State_Closed;

        private void OnConnect(IAsyncResult iar)
        {
            try
            {
                if (_state == SocketState.State_Closed) return;

                var socket = (Socket)iar.AsyncState;
                socket.EndConnect(iar);
                _state = SocketState.State_Connected;
                socket.BeginReceive(_recvBuffer, _currRecvLen, _recvBuffer.Length - _currRecvLen,
                                    SocketFlags.None, _recvCallback, socket);
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] 连接回调异常: ", ex.Message);
                Close();
            }
        }

        private void RecvCallback(IAsyncResult ar)
        {
            try
            {
                if (_state == SocketState.State_Closed) return;

                var socket = (Socket)ar.AsyncState;
                int received = socket.EndReceive(ar);
                if (received > 0)
                {
                    TotalRecvBytes += received;
                    _currRecvLen += received;

                    if (!DetectPacket())
                    {
                        if (_currRecvLen >= _recvBuffer.Length)
                        {
                            XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] 缓冲区已满，关闭连接");
                            Close();
                            return;
                        }
                        socket.BeginReceive(_recvBuffer, _currRecvLen, _recvBuffer.Length - _currRecvLen,
                                            SocketFlags.None, _recvCallback, socket);
                    }
                }
                else
                {
                    XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] 对端正常关闭连接");
                    Close();
                }
            }
            catch (ObjectDisposedException)
            {
                // 主动 Close 后的正常异常，忽略
            }
            catch (SocketException ex)
            {
                XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] 接收异常: ", ex.Message);
                Close();
            }
            catch (Exception ex)
            {
                XDebug.singleton.AddWarningLog("[XFetchVersionNetwork] 接收异常: ", ex.Message);
                Close();
            }
        }

        /// <summary>从缓冲区切出一个完整包；成功则回调文本并返回 true。</summary>
        public bool DetectPacket()
        {
            if (_currRecvLen <= 0) return false;

            int packetLength = BreakPacket(_recvBuffer, 0, _currRecvLen);
            if (packetLength == 0) return false;

            byte[] packet = new byte[packetLength];
            Array.Copy(_recvBuffer, 0, packet, 0, packetLength);
            string text = Encoding.UTF8.GetString(packet, 4, packetLength - 4);

            OnServerVersion?.Invoke(text);
            return true;
        }

        /// <summary>4 字节长度头 + 负载。返回整包字节数（含头）；不足一包返回 0。</summary>
        public int BreakPacket(byte[] data, int index, int len)
        {
            if (len < 4) return 0;
            int payload = BitConverter.ToInt32(data, index);
            if (payload <= 0 || payload > len - 4) return 0;
            return payload + 4;
        }
    }
}
