using System;
using System.Security.Cryptography;
using System.Text;
using Common.ICommon;

namespace Common.Common
{
    public class Encryptor : IEncryptor
    {
        private const int V2Iterations = 100000;
        private const int V1Iterations = 10000;

        public string MD5Hash(string text)
        {
            MD5 md5 = new MD5CryptoServiceProvider();
            md5.ComputeHash(ASCIIEncoding.ASCII.GetBytes(text));
            byte[] result = md5.Hash;
            StringBuilder strBuilder = new StringBuilder();
            for (int i = 0; i < result.Length; i++)
                strBuilder.Append(result[i].ToString("x2"));
            return strBuilder.ToString();
        }

        public string HmacSha256Hash(string rawData)
        {
            using (SHA256 sha256Hash = SHA256.Create())
            {
                byte[] bytes = sha256Hash.ComputeHash(Encoding.UTF8.GetBytes(rawData));
                StringBuilder builder = new StringBuilder();
                for (int i = 0; i < bytes.Length; i++)
                    builder.Append(bytes[i].ToString("x2"));
                return builder.ToString();
            }
        }

        public string HashPassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                throw new ArgumentNullException("password");

            byte[] salt;
            using (var rng = new RNGCryptoServiceProvider())
                rng.GetBytes(salt = new byte[16]);

            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, V2Iterations, HashAlgorithmName.SHA256))
            {
                byte[] hash = pbkdf2.GetBytes(32);
                return "$pbkdf2-v2$" + V2Iterations + "$"
                    + Convert.ToBase64String(salt) + "$"
                    + Convert.ToBase64String(hash);
            }
        }

        public bool VerifyPassword(string password, string hashedPassword)
        {
            if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hashedPassword))
                return false;

            // Format 1: PBKDF2-v2 ($pbkdf2-v2$<iterations>$<saltB64>$<hashB64>)
            if (hashedPassword.StartsWith("$pbkdf2-v2$"))
            {
                try
                {
                    string[] parts = hashedPassword.Split('$');
                    // ["", "pbkdf2-v2", iterations, saltB64, hashB64]
                    if (parts.Length != 5) return false;
                    int iterations = int.Parse(parts[2]);
                    if (iterations < 1) return false;
                    byte[] salt = Convert.FromBase64String(parts[3]);
                    if (salt.Length < 16) return false;
                    byte[] storedHash = Convert.FromBase64String(parts[4]);
                    if (storedHash.Length != 32) return false;
                    using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
                    {
                        byte[] computed = pbkdf2.GetBytes(32);
                        return ConstantTimeEquals(computed, storedHash);
                    }
                }
                catch { return false; }
            }

            // Format 2: MD5 legacy (32 hex chars)
            if (hashedPassword.Length == 32
                && System.Text.RegularExpressions.Regex.IsMatch(hashedPassword, @"^[a-fA-F0-9]+$"))
            {
                string md5 = MD5Hash(password);
                return hashedPassword.Equals(md5, StringComparison.OrdinalIgnoreCase);
            }

            // Format 3: PBKDF2-v1 (Base64 of 36 bytes = 16 salt + 20 SHA1 hash)
            try
            {
                byte[] hashBytes = Convert.FromBase64String(hashedPassword);
                if (hashBytes.Length != 36) return false;
                byte[] salt = new byte[16];
                Array.Copy(hashBytes, 0, salt, 0, 16);
                using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, V1Iterations))
                {
                    byte[] computed = pbkdf2.GetBytes(20);
                    byte[] stored = new byte[20];
                    Array.Copy(hashBytes, 16, stored, 0, 20);
                    return ConstantTimeEquals(computed, stored);
                }
            }
            catch { return false; }
        }

        private static bool ConstantTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
