using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace MechJourney
{
    public static class Security
    {
        private const int SaltSize = 16;
        private const int HashSize = 32;
        private const int Iterations = 100000;

        public static string HashPassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new ArgumentException("Password cannot be empty.");

            byte[] salt = new byte[SaltSize];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }

            byte[] hash = Pbkdf2Sha256(password, salt, Iterations, HashSize);
            return string.Format("pbkdf2_sha256${0}${1}${2}",
                Iterations,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(hash));
        }

        public static bool VerifyPassword(string password, string storedHash)
        {
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
                return false;

            string[] parts = storedHash.Split('$');
            if (parts.Length != 4 || parts[0] != "pbkdf2_sha256")
                return false;

            int iterations;
            if (!int.TryParse(parts[1], out iterations) || iterations < 1000)
                return false;

            byte[] salt;
            byte[] expectedHash;
            try
            {
                salt = Convert.FromBase64String(parts[2]);
                expectedHash = Convert.FromBase64String(parts[3]);
            }
            catch
            {
                return false;
            }

            byte[] actualHash = Pbkdf2Sha256(password, salt, iterations, expectedHash.Length);
            return ConstantTimeEquals(actualHash, expectedHash);
        }

        // Pure managed PBKDF2 with HMAC-SHA256 (compatible with .NET Framework 4.8)
        private static byte[] Pbkdf2Sha256(string password, byte[] salt, int iterations, int outputBytes)
        {
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
            using (var hmac = new HMACSHA256(passwordBytes))
            {
                int hashLen = hmac.HashSize / 8;
                int blockCount = (int)Math.Ceiling((double)outputBytes / hashLen);
                byte[] derived = new byte[blockCount * hashLen];

                for (int block = 1; block <= blockCount; block++)
                {
                    byte[] blockInput = new byte[salt.Length + 4];
                    Buffer.BlockCopy(salt, 0, blockInput, 0, salt.Length);
                    blockInput[salt.Length] = (byte)(block >> 24);
                    blockInput[salt.Length + 1] = (byte)(block >> 16);
                    blockInput[salt.Length + 2] = (byte)(block >> 8);
                    blockInput[salt.Length + 3] = (byte)(block);

                    byte[] u = hmac.ComputeHash(blockInput);
                    byte[] t = new byte[u.Length];
                    Buffer.BlockCopy(u, 0, t, 0, u.Length);

                    for (int i = 2; i <= iterations; i++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < t.Length; j++)
                        {
                            t[j] ^= u[j];
                        }
                    }

                    Buffer.BlockCopy(t, 0, derived, (block - 1) * hashLen, hashLen);
                }

                byte[] result = new byte[outputBytes];
                Buffer.BlockCopy(derived, 0, result, 0, outputBytes);
                return result;
            }
        }

        public static bool ConstantTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
                return false;

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        public static string GenerateSecureToken(int byteCount = 32)
        {
            byte[] bytes = new byte[byteCount];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return ToBase64Url(bytes);
        }

        public static string SignSessionToken(string tokenId, string role, string secret)
        {
            string payload = tokenId + "." + role;
            byte[] keyBytes = Encoding.UTF8.GetBytes(secret);
            using (var hmac = new HMACSHA256(keyBytes))
            {
                byte[] sig = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                return payload + "." + ToBase64Url(sig);
            }
        }

        public static bool VerifySignedToken(string signedToken, string expectedRole, string secret, out string tokenId)
        {
            tokenId = null;
            if (string.IsNullOrWhiteSpace(signedToken))
                return false;

            string[] parts = signedToken.Split('.');
            if (parts.Length != 3)
                return false;

            if (!string.Equals(parts[1], expectedRole, StringComparison.Ordinal))
                return false;

            string payload = parts[0] + "." + parts[1];
            byte[] keyBytes = Encoding.UTF8.GetBytes(secret);
            using (var hmac = new HMACSHA256(keyBytes))
            {
                byte[] expectedSig = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
                byte[] actualSig;
                try
                {
                    actualSig = FromBase64Url(parts[2]);
                }
                catch
                {
                    return false;
                }

                if (!ConstantTimeEquals(expectedSig, actualSig))
                    return false;
            }

            tokenId = parts[0];
            return true;
        }

        public static bool IsValidPdfHeader(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 5)
                return false;
            // %PDF-
            return bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D;
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "document.pdf";

            var sb = new StringBuilder();
            foreach (char c in name)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')
                    sb.Append(c);
                else if (c == ' ')
                    sb.Append('_');
            }
            string cleaned = sb.ToString().Trim('.');
            if (string.IsNullOrEmpty(cleaned))
                cleaned = "document";
            if (!cleaned.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                cleaned += ".pdf";
            return cleaned;
        }

        private static string ToBase64Url(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static byte[] FromBase64Url(string text)
        {
            string s = text.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
            }
            return Convert.FromBase64String(s);
        }
    }
}
