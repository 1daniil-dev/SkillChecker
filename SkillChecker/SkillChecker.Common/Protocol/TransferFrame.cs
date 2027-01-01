using System.Buffers.Binary;
using System.Text;

namespace SkillChecker.Common.Protocol
{
    internal enum FrameKind : byte { Data = 1, Begin, Ready, Part, Received }

    // Длина тела проставляется ProtocolFramer. Числа и GUID передаются в сетевом порядке.
    internal sealed record TransferFrame(FrameKind Kind, Guid Request, Guid Transfer,
        int Number = 0, byte[]? Content = null, string Command = "")
    {
        private const int Header = 38; // вид, два GUID, число, длина имени команды
        private const int MaxName = 64;
        public const int SingleLimit = ProtocolFramer.MaxFrameSize - Header - MaxName;

        public byte[] Encode()
        {
            Validate();
            var bytes = new byte[Header + Command.Length + (Content?.Length ?? 0)];
            bytes[0] = (byte)Kind;
            Request.TryWriteBytes(bytes.AsSpan(1), true, out _);
            Transfer.TryWriteBytes(bytes.AsSpan(17), true, out _);
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(33), Number);
            bytes[37] = (byte)Command.Length;
            Encoding.ASCII.GetBytes(Command, bytes.AsSpan(Header));
            Content?.CopyTo(bytes, Header + Command.Length);
            return bytes;
        }

        public static TransferFrame Decode(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < Header || bytes.Length > ProtocolFramer.MaxFrameSize ||
                bytes[37] > MaxName || bytes.Length < Header + bytes[37])
                throw new ProtocolException("Неверная длина заголовка кадра.");
            int offset = Header + bytes[37];
            var frame = new TransferFrame((FrameKind)bytes[0], new Guid(bytes.Slice(1, 16), true),
                new Guid(bytes.Slice(17, 16), true), BinaryPrimitives.ReadInt32BigEndian(bytes[33..]),
                offset == bytes.Length ? null : bytes[offset..].ToArray(),
                Encoding.ASCII.GetString(bytes[Header..offset]));
            frame.Validate();
            return frame;
        }

        private void Validate()
        {
            if (Request == Guid.Empty || (Kind == FrameKind.Data) != (Transfer == Guid.Empty))
                throw new ProtocolException("Неверный идентификатор кадра.");

            bool hasCommand = Kind is FrameKind.Data or FrameKind.Begin;
            if (hasCommand != (Command.Length > 0) || Command.Length > MaxName ||
                Command.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                throw new ProtocolException("Недопустимое имя команды.");
            if (hasCommand) MessageLimits.Check(Command, Number);

            int size = Content?.Length ?? 0;
            bool valid = Kind switch
            {
                FrameKind.Data => size is > 0 and <= SingleLimit && size <= Number,
                FrameKind.Begin => size == 40, // длина, число частей и SHA-256
                FrameKind.Ready or FrameKind.Received => size == 0 && Number == 0,
                FrameKind.Part => Number > 0 && size is > 0 and <= MessageLimits.PartBytes,
                _ => false
            };
            if (!valid) throw new ProtocolException("Неверное содержимое кадра.");
        }
    }
}
