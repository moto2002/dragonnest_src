using System;

namespace NewFramework.Net
{
    /// <summary>包类型标记（原版 RPC 区分请求/响应/错误）。</summary>
    public enum NetPacketFlags : byte
    {
        Ptc = 0,          // 单向下行通知
        RpcRequest = 1,   // 请求（客户端→服务器）
        RpcResponse = 2,  // 响应（服务器→客户端，带同一 tagId）
        RpcError = 3,     // 错误响应（负载前 4 字节为 int32 错误码）
    }

    /// <summary>框架内统一的网络错误码（RPC onError / 断线回调）。</summary>
    public static class NetErrorCode
    {
        public const int ProtocolError = -100;
        public const int Timeout = -1;
        public const int Disconnected = -2;
        public const int SendFailed = -3;
        public const int ConnectFailed = -4;
    }

    /// <summary>一个完整的应用层包（已去掉长度头）。</summary>
    public sealed class NetPacket
    {
        public uint Type;
        public NetPacketFlags Flags;
        public uint TagID;
        public byte[] Payload;

        public int PayloadLength => Payload != null ? Payload.Length : 0;

        public override string ToString()
        {
            return $"NetPacket(type={Type}, flags={Flags}, tag={TagID}, len={PayloadLength})";
        }
    }

    /// <summary>
    /// 应用层协议常量与编解码。
    ///
    /// 线路格式（与 XFetchVersionNetwork 的 4 字节长度头保持一致）：
    ///   [int32 bodyLen][uint32 type][byte flags][uint32 tagId][payload ...]
    ///   bodyLen = 9 + payloadLen（不含自身 4 字节）
    /// 所有整数为小端（BitConverter 在 x86/ARM 上即小端；协议按小端约定）。
    /// </summary>
    public static class NetProtocol
    {
        public const int LengthSize = 4;
        public const int HeaderSize = 13;              // 4 + 4 + 1 + 4
        public const int BodyHeaderSize = 9;           // bodyLen 之后的固定头
        public const int MaxPacketSize = 16 * 1024 * 1024;

        /// <summary>心跳包类型（负载为空，服务器可回同类型 ack）。</summary>
        public const uint HeartbeatType = 0xFFFFFFFEu;

        /// <summary>心跳 ack 类型。</summary>
        public const uint HeartbeatAckType = 0xFFFFFFFDu;

        /// <summary>Ping 请求类型（tagId 为序号，负载为空），服务器回 PingAckType + 同 tagId。</summary>
        public const uint PingType = 0xFFFFFFFCu;

        /// <summary>Ping 应答类型（由 XNetClient 在收到时直接截获计算 RTT，不进业务队列）。</summary>
        public const uint PingAckType = 0xFFFFFFFBu;

        /// <summary>组包。payload 可为空。</summary>
        public static byte[] Build(uint type, NetPacketFlags flags, uint tagId, byte[] payload, int offset = 0, int length = -1)
        {
            if (payload == null) { offset = 0; length = 0; }
            else if (length < 0) length = payload.Length;

            int body = BodyHeaderSize + length;
            var buffer = new byte[LengthSize + body];
            Buffer.BlockCopy(BitConverter.GetBytes(body), 0, buffer, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(type), 0, buffer, 4, 4);
            buffer[8] = (byte)flags;
            Buffer.BlockCopy(BitConverter.GetBytes(tagId), 0, buffer, 9, 4);
            if (length > 0) Buffer.BlockCopy(payload, offset, buffer, HeaderSize, length);
            return buffer;
        }

        /// <summary>
        /// 从缓冲区切一个包。成功返回 true 并给出 consumed（含长度头）。
        /// 数据不足返回 false / consumed=0；长度非法时 consumed=available（整段丢弃，避免死循环）。
        /// </summary>
        public static bool TryParse(byte[] buffer, int offset, int available, out NetPacket packet, out int consumed)
        {
            packet = null;
            consumed = 0;
            if (buffer == null || available < LengthSize) return false;

            int body = BitConverter.ToInt32(buffer, offset);
            if (body < BodyHeaderSize || body > MaxPacketSize)
            {
                consumed = available;   // 流已错位，整段丢弃
                return false;
            }

            int total = LengthSize + body;
            if (available < total) return false;

            int p = offset + LengthSize;
            packet = new NetPacket
            {
                Type = BitConverter.ToUInt32(buffer, p),
                Flags = (NetPacketFlags)buffer[p + 4],
                TagID = BitConverter.ToUInt32(buffer, p + 5),
            };

            int payloadLen = body - BodyHeaderSize;
            if (payloadLen > 0)
            {
                packet.Payload = new byte[payloadLen];
                Buffer.BlockCopy(buffer, p + BodyHeaderSize, packet.Payload, 0, payloadLen);
            }

            consumed = total;
            return true;
        }

        /// <summary>从 RpcError 包中取 int32 错误码。</summary>
        public static int ReadErrorCode(NetPacket packet)
        {
            if (packet?.Payload == null || packet.Payload.Length < 4) return NetErrorCode.ProtocolError;
            return BitConverter.ToInt32(packet.Payload, 0);
        }
    }
}
