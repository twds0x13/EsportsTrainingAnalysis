using System;
using System.Security.Cryptography;
using System.Text;

namespace EsportsTraining.Client.Persistence
{
    public static class LocalAccountKey
    {
        public static string FromExternalIdentity(string issuer, string subject)
        {
            if (string.IsNullOrWhiteSpace(issuer)) throw new ArgumentException("Issuer is required.", nameof(issuer));
            if (string.IsNullOrWhiteSpace(subject)) throw new ArgumentException("Subject is required.", nameof(subject));

            var input = issuer.Trim() + "\n" + subject.Trim();
            using (var sha256 = SHA256.Create())
            {
                var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(input));
                var builder = new StringBuilder(bytes.Length * 2);
                foreach (var value in bytes) builder.Append(value.ToString("x2"));
                return builder.ToString();
            }
        }
    }
}
