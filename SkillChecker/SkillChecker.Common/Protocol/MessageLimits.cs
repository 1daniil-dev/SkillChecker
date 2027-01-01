using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("SkillChecker.Tests")]

namespace SkillChecker.Common.Protocol
{
    public static class MessageLimits
    {
        public const int MaxMessageBytes = 16_000_000;
        public const int PartBytes = 500_000;
        public const int CompressionThreshold = 4096;
        public const int ControlBytes = 64_000;

        public static int Limit(string command) => command switch
        {
            Commands.TestData or Commands.TestsList or Commands.SubmitOnce or Commands.Result
                or RunState.Command or Commands.Review => MaxMessageBytes,
            _ => ControlBytes
        };

        public static void Check(string command, int bytes)
        {
            int max = Limit(command);
            if (bytes <= 0 || bytes > max)
                throw new ProtocolException($"Размер сообщения {bytes} байт вне диапазона от 1 до {max}.");
        }

        public static int Parts(int length)
        {
            if (length <= 0 || length > MaxMessageBytes)
                throw new ProtocolException("Недопустимый размер передачи.");
            return (length - 1) / PartBytes + 1;
        }
    }
}
