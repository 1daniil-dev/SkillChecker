using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SkillChecker.Common.Protocol
{
    public sealed class CertificateMismatchException : AuthenticationException
    {
        public string Fingerprint { get; }

        public CertificateMismatchException(string fingerprint) : base("Сертификат преподавателя не подтверждён.")
        {
            Fingerprint = fingerprint;
        }
    }

    public static class SecureChannel
    {
        public static string Fingerprint(X509Certificate certificate)
        {
            return certificate.GetCertHashString(HashAlgorithmName.SHA256);
        }

        public static string Display(string hash)
        {
            return string.Join(" ", hash.Chunk(8).Select(group => new string(group)));
        }

        public static X509Certificate2 CreateCertificate(bool persist = false)
        {
            using RSA key = RSA.Create(2048);
            CertificateRequest request = new CertificateRequest("CN=SkillChecker Teacher", key,
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, true));
            DateTimeOffset now = DateTimeOffset.UtcNow;
            using var certificate = request.CreateSelfSigned(now.AddMinutes(-5), now.AddYears(2));
            byte[] pfx = certificate.Export(X509ContentType.Pfx);
            try
            {
                var flags = X509KeyStorageFlags.UserKeySet;
                if (persist) flags |= X509KeyStorageFlags.PersistKeySet;
                return X509CertificateLoader.LoadPkcs12(pfx, null, flags);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(pfx);
            }
        }

        public static async Task<SslStream> ConnectAsync(Stream transport, string host, string? trusted, CancellationToken token)
        {
            string? mismatch = null;
            SslStream tls = new SslStream(transport, false, (_, certificate, _, _) =>
            {
                if (certificate is not X509Certificate2 peer || DateTime.Now < peer.NotBefore || DateTime.Now > peer.NotAfter)
                    return false;
                string hash = Fingerprint(peer);
                if (hash == trusted) return true;
                mismatch = hash;
                return false;
            });
            try
            {
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = host,
                    AllowTlsResume = false
                }, token).ConfigureAwait(false);
                return tls;
            }
            catch
            {
                tls.Dispose();
                if (mismatch != null) throw new CertificateMismatchException(mismatch);
                throw;
            }
        }
    }
}
