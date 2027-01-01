using System.Buffers;
using System.IO.Compression;

namespace SkillChecker.Common.Protocol
{
    internal sealed record MessageBody(byte[] Bytes, int OriginalLength)
    {
        public bool Compressed => Bytes.Length != OriginalLength;

        // Секреты входа и короткие служебные сообщения не сжимаем.
        public static bool CanCompress(string type) =>
            type is Commands.TestData or Commands.TestsList or Commands.SubmitOnce or Commands.Review;

        public static MessageBody Prepare(ProtocolMessage message, byte[] raw)
        {
            MessageLimits.Check(message.Type, raw.Length);
            if (raw.Length >= MessageLimits.CompressionThreshold && message.Ticket == null && CanCompress(message.Type))
            {
                using var buffer = new MemoryStream();
                using (var encoder = new BrotliStream(buffer, CompressionLevel.Fastest, true))
                    encoder.Write(raw);
                if (buffer.Length < raw.Length)
                    return new MessageBody(buffer.ToArray(), raw.Length);
            }
            return new MessageBody(raw, raw.Length);
        }

        public byte[] Decode(string type)
        {
            MessageLimits.Check(type, OriginalLength);
            if (!Compressed) return Bytes;
            if (Bytes.Length == 0 || Bytes.Length > OriginalLength || !CanCompress(type))
                throw new ProtocolException("Некорректный размер или тип сжатого сообщения.");

            using var decoder = new BrotliDecoder();
            byte[] raw = new byte[OriginalLength];
            var status = decoder.Decompress(Bytes, raw, out int consumed, out int written);
            if (status != OperationStatus.Done || consumed != Bytes.Length || written != OriginalLength)
                throw new ProtocolException("Не удалось распаковать сообщение целиком.");
            return raw;
        }
    }
}
