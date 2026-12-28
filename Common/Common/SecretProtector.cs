using System;
using System.Configuration;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Common.ICommon;

namespace Common.Common
{
    public class SecretProtector : ISecretProtector
    {
        private const string EncPrefix = "enc:";
        private const string V1Tag = "enc:v1:";

        private readonly string _masterKeyBase64;
        private byte[] _encKey;
        private byte[] _macKey;
        private readonly object _keyLock = new object();

        public SecretProtector()
        {
            _masterKeyBase64 = ConfigurationManager.AppSettings["SecretMasterKeyBase64"];
        }

        public SecretProtector(string masterKeyBase64)
        {
            _masterKeyBase64 = masterKeyBase64;
        }

        private void EnsureKeys()
        {
            if (_encKey != null) return;
            lock (_keyLock)
            {
                if (_encKey != null) return;

                if (string.IsNullOrEmpty(_masterKeyBase64))
                    throw new InvalidOperationException("SecretMasterKeyBase64 is not configured.");

                byte[] master;
                try { master = Convert.FromBase64String(_masterKeyBase64); }
                catch { throw new InvalidOperationException("SecretMasterKeyBase64 is not configured."); }

                if (master.Length < 32)
                {
                    Array.Clear(master, 0, master.Length);
                    throw new InvalidOperationException("SecretMasterKeyBase64 is not configured.");
                }

                try
                {
                    _encKey = HmacDeriveKey(master, "BVTL-ENC");
                    _macKey = HmacDeriveKey(master, "BVTL-MAC");
                }
                finally
                {
                    Array.Clear(master, 0, master.Length);
                }
            }
        }

        private static byte[] HmacDeriveKey(byte[] master, string label)
        {
            using (var hmac = new HMACSHA256(master))
                return hmac.ComputeHash(Encoding.UTF8.GetBytes(label));
        }

        public string Protect(string plaintext, out string keyVersion)
        {
            if (plaintext == null) throw new ArgumentNullException("plaintext");
            EnsureKeys();

            byte[] iv = new byte[16];
            using (var rng = new RNGCryptoServiceProvider())
                rng.GetBytes(iv);

            byte[] cipher;
            using (var aes = Aes.Create())
            {
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = _encKey;
                aes.IV = iv;
                using (var enc = aes.CreateEncryptor())
                {
                    byte[] plain = Encoding.UTF8.GetBytes(plaintext);
                    cipher = enc.TransformFinalBlock(plain, 0, plain.Length);
                }
            }

            // Encrypt-then-MAC: HMAC over IV || ciphertext
            byte[] macInput = new byte[iv.Length + cipher.Length];
            Buffer.BlockCopy(iv, 0, macInput, 0, iv.Length);
            Buffer.BlockCopy(cipher, 0, macInput, iv.Length, cipher.Length);

            byte[] mac;
            using (var hmac = new HMACSHA256(_macKey))
                mac = hmac.ComputeHash(macInput);

            // Blob = IV(16) || cipher(var) || MAC(32)
            byte[] blob = new byte[iv.Length + cipher.Length + mac.Length];
            Buffer.BlockCopy(iv, 0, blob, 0, iv.Length);
            Buffer.BlockCopy(cipher, 0, blob, iv.Length, cipher.Length);
            Buffer.BlockCopy(mac, 0, blob, iv.Length + cipher.Length, mac.Length);

            keyVersion = "v1";
            return V1Tag + Convert.ToBase64String(blob);
        }

        public string Unprotect(string ciphertext, string keyVersion)
        {
            if (string.IsNullOrEmpty(ciphertext) || !ciphertext.StartsWith(EncPrefix))
                throw new FormatException("Value is not a protected secret.");

            EnsureKeys();

            string b64;
            if (ciphertext.StartsWith(V1Tag))
                b64 = ciphertext.Substring(V1Tag.Length);
            else
                throw new FormatException("Value is not a protected secret.");

            byte[] blob;
            try { blob = Convert.FromBase64String(b64); }
            catch { throw new FormatException("Value is not a protected secret."); }

            // Minimum: IV(16) + 1 cipher block(16) + MAC(32) = 64
            if (blob.Length < 64)
                throw new CryptographicException("Secret integrity validation failed.");

            int cipherLen = blob.Length - 16 - 32;
            byte[] iv = new byte[16];
            byte[] cipher = new byte[cipherLen];
            byte[] storedMac = new byte[32];

            Buffer.BlockCopy(blob, 0, iv, 0, 16);
            Buffer.BlockCopy(blob, 16, cipher, 0, cipherLen);
            Buffer.BlockCopy(blob, 16 + cipherLen, storedMac, 0, 32);

            byte[] macInput = new byte[16 + cipherLen];
            Buffer.BlockCopy(iv, 0, macInput, 0, 16);
            Buffer.BlockCopy(cipher, 0, macInput, 16, cipherLen);

            byte[] expectedMac;
            using (var hmac = new HMACSHA256(_macKey))
                expectedMac = hmac.ComputeHash(macInput);

            if (!ConstantTimeEquals(storedMac, expectedMac))
                throw new CryptographicException("Secret integrity validation failed.");

            using (var aes = Aes.Create())
            {
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = _encKey;
                aes.IV = iv;
                using (var dec = aes.CreateDecryptor())
                {
                    byte[] plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
                    return Encoding.UTF8.GetString(plain);
                }
            }
        }

        public string Mask(string secret)
        {
            if (string.IsNullOrEmpty(secret) || secret.Length <= 4)
                return "••••";
            return "••••" + secret.Substring(secret.Length - 4);
        }

        public string RedactText(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            // Bearer token
            input = Regex.Replace(
                input,
                @"Bearer\s+[A-Za-z0-9\-._~+/]+=*",
                "Bearer ••••",
                RegexOptions.IgnoreCase);

            // JSON "key": "value"
            input = Regex.Replace(
                input,
                @"""(token|password|pwd|secret|apikey|TokenApi)""\s*:\s*""[^""]*""",
                m => "\"" + m.Groups[1].Value + "\": \"••••\"",
                RegexOptions.IgnoreCase);

            // key=value or key: value (non-JSON plaintext)
            input = Regex.Replace(
                input,
                @"(token|password|pwd|secret|apikey|TokenApi)\s*[=:]\s*""?[^""&\s,}]+",
                m => m.Groups[1].Value + "=••••",
                RegexOptions.IgnoreCase);

            // Encrypted token literals (enc:version:base64data) — always a secret regardless of surrounding context
            input = Regex.Replace(
                input,
                @"enc:[a-z0-9_]+:[A-Za-z0-9+/=]+",
                "enc:••••",
                RegexOptions.IgnoreCase);

            return input;
        }

        public bool IsProtected(string value)
        {
            return !string.IsNullOrEmpty(value) && value.StartsWith(EncPrefix);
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
