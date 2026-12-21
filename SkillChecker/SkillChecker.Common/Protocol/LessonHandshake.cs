using Org.BouncyCastle.Crypto.Agreement.JPake;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Crypto;

namespace SkillChecker.Common.Protocol
{
    public static class LessonHandshake
    {
        public const string Mode = "JPAKE-1";

        public static async Task VerifyAsync(Stream stream, ProtocolMessage hello, string code,
            string fingerprint, bool teacher, CancellationToken token)
        {
            string context = ":" + fingerprint + ":" + hello.RequestId.ToString("N");
            string local = (teacher ? "teacher" : "student") + context;
            string remote = (teacher ? "student" : "teacher") + context;
            var participant = new JPakeParticipant(local, code.ToCharArray());

            async Task<BigInteger[]> Exchange(string type, params BigInteger[] values)
            {
                var message = hello.Reply(type, values.Select(value => value.ToByteArray()).ToArray());
                await message.SendAsync(stream, token).ConfigureAwait(false);
                var incoming = await ProtocolMessage.ReadAsync(stream, token).ConfigureAwait(false);
                var data = incoming.Response<byte[][]>(hello, type);
                if (data.Length != values.Length || data.Any(item => item == null || item.Length is < 1 or > 385))
                    throw new ProtocolException("Некорректное подтверждение кода.");
                return data.Select(bytes => new BigInteger(bytes)).ToArray();
            }

            try
            {
                var first = participant.CreateRound1PayloadToSend();
                var a = await Exchange("JOIN_1", first.Gx1, first.Gx2,
                    first.KnowledgeProofForX1[0], first.KnowledgeProofForX1[1],
                    first.KnowledgeProofForX2[0], first.KnowledgeProofForX2[1]).ConfigureAwait(false);
                participant.ValidateRound1PayloadReceived(new JPakeRound1Payload(remote, a[0], a[1],
                    new[] { a[2], a[3] }, new[] { a[4], a[5] }));

                var second = participant.CreateRound2PayloadToSend();
                var b = await Exchange("JOIN_2", second.A, second.KnowledgeProofForX2s[0],
                    second.KnowledgeProofForX2s[1]).ConfigureAwait(false);
                participant.ValidateRound2PayloadReceived(new JPakeRound2Payload(remote, b[0], new[] { b[1], b[2] }));

                var key = participant.CalculateKeyingMaterial();
                var third = participant.CreateRound3PayloadToSend(key);
                var c = await Exchange("JOIN_3", third.MacTag).ConfigureAwait(false);
                participant.ValidateRound3PayloadReceived(new JPakeRound3Payload(remote, c[0]), key);
            }
            catch (CryptoException)
            {
                throw new ProtocolException("Код занятия не подтверждён. Уточните код у преподавателя.");
            }
        }
    }
}
