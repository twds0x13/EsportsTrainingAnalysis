using System;
using System.Security.Cryptography;
using System.Text;

namespace EsportsTraining.Client.Networking
{
    internal static class PkceUtility
    {
        public static string CreateCodeVerifier()
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Base64UrlEncode(bytes);
        }

        public static string CreateCodeChallenge(string verifier)
        {
            if (string.IsNullOrWhiteSpace(verifier)) throw new ArgumentException("A code verifier is required.", nameof(verifier));
            using (var sha256 = SHA256.Create()) return Base64UrlEncode(sha256.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        }

        public static string CreateState()
        {
            var bytes = new byte[24];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Base64UrlEncode(bytes);
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
