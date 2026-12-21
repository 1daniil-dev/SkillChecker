using System.Net;
using System.Security.Cryptography;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    public sealed class LessonAccess
    {
        private readonly object _sync = new();
        private readonly Dictionary<IPAddress, int> _attempts = new();
        private readonly SemaphoreSlim[] _slots = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
        private long _reset;
        private long _expires;
        private string? _code;
        private int _total;

        public LessonAccess() => SetRequired(true);

        public string? Code
        {
            get
            {
                lock (_sync)
                {
                    if (_code != null && Environment.TickCount64 >= _expires) SetRequired(true);
                    return _code;
                }
            }
        }

        public void SetRequired(bool required)
        {
            lock (_sync)
            {
                _code = required ? RandomNumberGenerator.GetInt32(1000000).ToString("D6") : null;
                _expires = Environment.TickCount64 + 90 * 60_000;
                _reset = 0;
            }
        }

        public async Task<bool> AcceptAsync(Stream stream, ProtocolMessage hello, IPAddress address,
            string fingerprint, CancellationToken token)
        {
            string? code = Code;
            bool requested = hello.Payload.ValueKind == System.Text.Json.JsonValueKind.String &&
                hello.Body<string>() == LessonHandshake.Mode;
            string? why = null;
            if (code == null)
            {
                if (!requested) return true;
                why = "У преподавателя отключён код. Уточните режим входа.";
            }
            else if (!requested) why = "Преподаватель требует код занятия.";

            if (why != null)
            {
                await hello.Error(why).SendAsync(stream, token).ConfigureAwait(false);
                return false;
            }

            var slot = _slots[(int)((uint)address.GetHashCode() % _slots.Length)];
            await slot.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!Reserve(address))
                {
                    await hello.Error("Слишком много попыток. Повторите вход через минуту.").SendAsync(stream, token).ConfigureAwait(false);
                    return false;
                }
                await hello.Reply("JOIN", LessonHandshake.Mode).SendAsync(stream, token).ConfigureAwait(false);
                await LessonHandshake.VerifyAsync(stream, hello, code!, fingerprint, true, token).ConfigureAwait(false);
                lock (_sync)
                {
                    if (Code != code) return false;
                    _attempts.Remove(address);
                    return true;
                }
            }
            finally
            {
                slot.Release();
            }
        }

        private bool Reserve(IPAddress address)
        {
            lock (_sync)
            {
                long now = Environment.TickCount64;
                if (now >= _reset)
                {
                    _attempts.Clear();
                    _total = 0;
                    _reset = now + 60_000;
                }
                _attempts.TryGetValue(address, out int attempts);
                if (attempts >= 5 || _total >= 100) return false;
                _attempts[address] = attempts + 1;
                _total++;
                return true;
            }
        }
    }
}
