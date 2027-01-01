using System.Buffers.Binary;
using System.Security.Cryptography;

namespace SkillChecker.Common.Protocol
{
    internal sealed class MessageTransfer
    {
        private readonly byte[] _encoded;
        private int _written;
        private int _next = 1;

        public TransferFrame Begin { get; }

        public static TransferFrame Describe(ProtocolMessage message, byte[] raw, MessageBody body)
        {
            if (body.Bytes.Length <= TransferFrame.SingleLimit)
                return new TransferFrame(FrameKind.Data, message.RequestId, Guid.Empty, raw.Length, body.Bytes, message.Type);

            byte[] metadata = new byte[40];
            BinaryPrimitives.WriteInt32BigEndian(metadata, body.Bytes.Length);
            BinaryPrimitives.WriteInt32BigEndian(metadata.AsSpan(4), MessageLimits.Parts(body.Bytes.Length));
            SHA256.HashData(raw, metadata.AsSpan(8));
            return new TransferFrame(FrameKind.Begin, message.RequestId, Guid.NewGuid(), raw.Length, metadata, message.Type);
        }

        public static IEnumerable<TransferFrame> Split(TransferFrame begin, byte[] body)
        {
            int number = 1;
            for (int offset = 0; offset < body.Length; offset += MessageLimits.PartBytes)
            {
                int count = Math.Min(MessageLimits.PartBytes, body.Length - offset);
                yield return new TransferFrame(FrameKind.Part, begin.Request, begin.Transfer, number++,
                    body.AsSpan(offset, count).ToArray());
            }
        }

        public MessageTransfer(TransferFrame begin)
        {
            if (begin.Kind != FrameKind.Begin || begin.Content is not { Length: 40 })
                throw new ProtocolException("Ожидалось начало передачи.");
            MessageLimits.Check(begin.Command, begin.Number);
            int length = BinaryPrimitives.ReadInt32BigEndian(begin.Content);
            int count = BinaryPrimitives.ReadInt32BigEndian(begin.Content.AsSpan(4));
            if (length <= TransferFrame.SingleLimit || length > begin.Number ||
                (length != begin.Number && !MessageBody.CanCompress(begin.Command)) ||
                count != MessageLimits.Parts(length))
                throw new ProtocolException("Неверные параметры передачи.");
            Begin = begin;
            _encoded = new byte[length];
        }

        public bool Append(TransferFrame part)
        {
            int size = Math.Min(MessageLimits.PartBytes, _encoded.Length - _written);
            if (size == 0 || part.Kind != FrameKind.Part || part.Number != _next || part.Request != Begin.Request ||
                part.Transfer != Begin.Transfer || part.Content?.Length != size)
                throw new ProtocolException("Нарушена последовательность частей.");
            part.Content.CopyTo(_encoded, _written);
            _written += size;
            _next++;
            return _written == _encoded.Length;
        }

        public ProtocolMessage Finish()
        {
            if (_written != _encoded.Length) throw new ProtocolException("Сообщение неполное.");
            var raw = new MessageBody(_encoded, Begin.Number).Decode(Begin.Command);
            if (!SHA256.HashData(raw).AsSpan().SequenceEqual(Begin.Content.AsSpan(8)))
                throw new ProtocolException("Не совпадает контрольная сумма сообщения.");
            return Parse(Begin, raw);
        }

        public static ProtocolMessage Parse(TransferFrame header, byte[] raw)
        {
            var message = ProtocolMessage.FromUtf8(raw);
            if (message.RequestId != header.Request || message.Type != header.Command ||
                message.Version != ProtocolMessage.CurrentVersion || (message.Ticket != null && message.Type != ProtocolMessage.Ping))
                throw new ProtocolException("Сообщение не соответствует заголовку.");
            return message;
        }
    }
}
