using System.Security.Cryptography.X509Certificates;
using SkillChecker.Common.Protocol;

namespace SkillCheckerServer
{
    internal static class TeacherCertificate
    {
        public static X509Certificate2 Load()
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            var matches = store.Certificates.Find(X509FindType.FindBySubjectDistinguishedName, "CN=SkillChecker Teacher", false);
            foreach (var certificate in matches)
            {
                if (certificate.HasPrivateKey && certificate.NotBefore <= DateTime.Now && certificate.NotAfter > DateTime.Now)
                    return certificate;
            }

            var created = SecureChannel.CreateCertificate(true);
            store.Add(created);
            return created;
        }
    }
}
