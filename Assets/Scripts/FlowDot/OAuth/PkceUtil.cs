using System;
using System.Security.Cryptography;
using System.Text;

namespace FlowDot.VR.OAuth
{
    /// <summary>
    /// RFC 7636 PKCE helpers. Verifier is 43–128 chars from the URL-safe set;
    /// challenge is base64url(SHA-256(verifier)) with no padding.
    /// </summary>
    public static class PkceUtil
    {
        const string UrlSafeAlphabet =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";

        /// <summary>Generate a fresh PKCE verifier of the given length (default 64).</summary>
        public static string GenerateVerifier(int length = 64)
        {
            if (length < 43 || length > 128)
            {
                throw new ArgumentOutOfRangeException(nameof(length), "PKCE verifier must be 43..128 chars");
            }
            byte[] buf = new byte[length];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(buf);
            }
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                sb.Append(UrlSafeAlphabet[buf[i] % UrlSafeAlphabet.Length]);
            }
            return sb.ToString();
        }

        /// <summary>Compute base64url(SHA-256(verifier)).</summary>
        public static string Challenge(string verifier)
        {
            using var sha = SHA256.Create();
            byte[] digest = sha.ComputeHash(Encoding.ASCII.GetBytes(verifier));
            return Base64Url(digest);
        }

        /// <summary>Random URL-safe state token.</summary>
        public static string GenerateState()
        {
            byte[] buf = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(buf);
            }
            return Base64Url(buf);
        }

        static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
    }
}
