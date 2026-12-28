using System;
using System.Security.Cryptography;
using Common.Common;
using Common.ICommon;
using Microsoft.VisualStudio.QualityTools.UnitTestFramework;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BVTL.Tests
{
    [TestClass]
    public class EncryptorTests
    {
        private Encryptor _encryptor;

        // 32-byte ASCII test key: "abcdefghijklmnopqrstuvwxyz123456"
        private const string TestKeyBase64 = "YWJjZGVmZ2hpamtsbW5vcHFyc3R1dnd4eXoxMjM0NTY=";

        [TestInitialize]
        public void Setup()
        {
            _encryptor = new Encryptor();
        }

        // ==================== HashPassword / VerifyPassword ====================

        [TestMethod]
        public void HashPassword_ShouldReturnValidPBKDF2String()
        {
            string rawPassword = "UserPass123!";
            string hashedPassword = _encryptor.HashPassword(rawPassword);

            Assert.IsFalse(string.IsNullOrEmpty(hashedPassword));
            Assert.IsTrue(hashedPassword.StartsWith("$pbkdf2-v2$"), "Hash should have $pbkdf2-v2$ prefix");
            Assert.IsTrue(_encryptor.VerifyPassword(rawPassword, hashedPassword), "Round-trip verify must pass");
        }

        [TestMethod]
        public void VerifyPassword_WithCorrectPassword_ShouldReturnTrue()
        {
            string rawPassword = "UserPass123!";
            string hashedPassword = _encryptor.HashPassword(rawPassword);

            bool isValid = _encryptor.VerifyPassword(rawPassword, hashedPassword);

            Assert.IsTrue(isValid);
        }

        [TestMethod]
        public void VerifyPassword_WithWrongPassword_ShouldReturnFalse()
        {
            string rawPassword = "UserPass123!";
            string wrongPassword = "WrongPassword!";
            string hashedPassword = _encryptor.HashPassword(rawPassword);

            bool isValid = _encryptor.VerifyPassword(wrongPassword, hashedPassword);

            Assert.IsFalse(isValid);
        }

        [TestMethod]
        public void VerifyPassword_WithLegacyMD5Hash_ShouldValidateFallback()
        {
            string rawPassword = "123456default";
            string legacyMD5Hash = _encryptor.MD5Hash(rawPassword);

            bool isValid = _encryptor.VerifyPassword(rawPassword, legacyMD5Hash);

            Assert.IsTrue(isValid);
        }

        [TestMethod]
        public void VerifyPassword_WithLegacyPBKDF2V1Hash_CorrectPassword_ShouldReturnTrue()
        {
            string password = "LegacyPass456";
            string v1Hash = ComputeV1Hash(password);

            bool isValid = _encryptor.VerifyPassword(password, v1Hash);

            Assert.IsTrue(isValid, "PBKDF2-v1 backward compat must work");
        }

        [TestMethod]
        public void VerifyPassword_WithLegacyPBKDF2V1Hash_WrongPassword_ShouldReturnFalse()
        {
            string v1Hash = ComputeV1Hash("LegacyPass456");

            bool isValid = _encryptor.VerifyPassword("WrongPassword!", v1Hash);

            Assert.IsFalse(isValid);
        }

        [TestMethod]
        public void VerifyPassword_WithWrongMD5Hash_ShouldReturnFalse()
        {
            string rawPassword = "123456default";
            string otherMD5 = _encryptor.MD5Hash("somethingelse");

            Assert.IsFalse(_encryptor.VerifyPassword(rawPassword, otherMD5));
        }

        [TestMethod]
        public void VerifyPassword_PBKDF2V2_EmptyHashSegment_ShouldReturnFalse()
        {
            // Regression: $pbkdf2-v2$100000$<salt>$ (empty hash) must NOT authenticate any password.
            // Previously GetBytes(0) returned [] and ConstantTimeEquals([], []) returned true.
            byte[] salt = new byte[16];
            string saltB64 = Convert.ToBase64String(salt);
            string malformed = "$pbkdf2-v2$100000$" + saltB64 + "$";

            Assert.IsFalse(_encryptor.VerifyPassword("anypassword", malformed),
                "Empty hash segment must reject all passwords");
            Assert.IsFalse(_encryptor.VerifyPassword("", malformed),
                "Empty hash segment must reject empty password too");
        }

        [TestMethod]
        public void VerifyPassword_PBKDF2V2_ShortHashSegment_ShouldReturnFalse()
        {
            // Regression: hash segment < 32 bytes must be rejected regardless of KDF output.
            byte[] salt = new byte[16];
            byte[] shortHash = new byte[16]; // only 16 bytes instead of required 32
            string malformed = "$pbkdf2-v2$100000$"
                + Convert.ToBase64String(salt) + "$"
                + Convert.ToBase64String(shortHash);

            Assert.IsFalse(_encryptor.VerifyPassword("anypassword", malformed),
                "Hash segment shorter than 32 bytes must be rejected");
        }

        [TestMethod]
        public void VerifyPassword_PBKDF2V2_ShortSaltSegment_ShouldReturnFalse()
        {
            // Salt < 16 bytes must be rejected.
            byte[] shortSalt = new byte[8];
            byte[] hash = new byte[32];
            string malformed = "$pbkdf2-v2$100000$"
                + Convert.ToBase64String(shortSalt) + "$"
                + Convert.ToBase64String(hash);

            Assert.IsFalse(_encryptor.VerifyPassword("anypassword", malformed),
                "Salt shorter than 16 bytes must be rejected");
        }

        // ==================== SecretProtector — Round-trip ====================

        [TestMethod]
        public void SecretProtector_RoundTrip_ShouldReturnOriginalPlaintext()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string plaintext = "MySecretToken123";

            string ciphertext = sp.Protect(plaintext, out string keyVersion);

            Assert.AreEqual("v1", keyVersion, "keyVersion should be v1");
            Assert.IsTrue(ciphertext.StartsWith("enc:v1:"), "Ciphertext prefix should be enc:v1:");

            string decrypted = sp.Unprotect(ciphertext, keyVersion);
            Assert.AreEqual(plaintext, decrypted);
        }

        [TestMethod]
        public void SecretProtector_TwoProtectCalls_ProduceDifferentCiphertexts()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string c1 = sp.Protect("SameToken", out _);
            string c2 = sp.Protect("SameToken", out _);

            Assert.AreNotEqual(c1, c2, "Each Protect call uses fresh IV, ciphertexts must differ");
        }

        // ==================== SecretProtector — Tamper detection ====================

        [TestMethod]
        [ExpectedException(typeof(CryptographicException))]
        public void SecretProtector_TamperedCiphertext_ShouldThrowCryptographicException()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string ciphertext = sp.Protect("SensitiveToken", out string keyVersion);

            // Flip last byte of raw blob (MAC region) then re-encode
            const string prefix = "enc:v1:";
            byte[] blob = Convert.FromBase64String(ciphertext.Substring(prefix.Length));
            blob[blob.Length - 1] ^= 0xFF;
            string tampered = prefix + Convert.ToBase64String(blob);

            sp.Unprotect(tampered, keyVersion);
        }

        [TestMethod]
        [ExpectedException(typeof(CryptographicException))]
        public void SecretProtector_WrongKey_ShouldThrowCryptographicException()
        {
            var sp1 = new SecretProtector(TestKeyBase64);
            string ciphertext = sp1.Protect("SensitiveToken", out string keyVersion);

            // Different key: 32 zero bytes
            string otherKey = Convert.ToBase64String(new byte[32]);
            var sp2 = new SecretProtector(otherKey);
            sp2.Unprotect(ciphertext, keyVersion);
        }

        [TestMethod]
        [ExpectedException(typeof(FormatException))]
        public void SecretProtector_PlaintextInput_ShouldThrowFormatException()
        {
            var sp = new SecretProtector(TestKeyBase64);
            sp.Unprotect("not-encrypted-value", null);
        }

        // ==================== SecretProtector — Missing key ====================

        [TestMethod]
        [ExpectedException(typeof(InvalidOperationException))]
        public void SecretProtector_EmptyKey_ShouldThrowInvalidOperationExceptionOnProtect()
        {
            var sp = new SecretProtector("");
            sp.Protect("secret", out _);
        }

        [TestMethod]
        [ExpectedException(typeof(InvalidOperationException))]
        public void SecretProtector_NullKey_ShouldThrowInvalidOperationExceptionOnProtect()
        {
            var sp = new SecretProtector((string)null);
            sp.Protect("secret", out _);
        }

        [TestMethod]
        [ExpectedException(typeof(InvalidOperationException))]
        public void SecretProtector_ShortKey_ShouldThrowInvalidOperationException()
        {
            // 16 bytes < 32 bytes minimum
            string shortKey = Convert.ToBase64String(new byte[16]);
            var sp = new SecretProtector(shortKey);
            sp.Protect("secret", out _);
        }

        // ==================== SecretProtector — IsProtected ====================

        [TestMethod]
        public void SecretProtector_IsProtected_ShouldDetectEncryptedValues()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string ciphertext = sp.Protect("token", out _);

            Assert.IsTrue(sp.IsProtected(ciphertext));
            Assert.IsFalse(sp.IsProtected("plaintext-token-123"));
            Assert.IsFalse(sp.IsProtected(""));
            Assert.IsFalse(sp.IsProtected(null));
        }

        // ==================== Mask ====================

        [TestMethod]
        public void Mask_NullInput_ShouldReturnBullets()
        {
            var sp = new SecretProtector(TestKeyBase64);
            Assert.AreEqual("••••", sp.Mask(null));
        }

        [TestMethod]
        public void Mask_EmptyInput_ShouldReturnBullets()
        {
            var sp = new SecretProtector(TestKeyBase64);
            Assert.AreEqual("••••", sp.Mask(""));
        }

        [TestMethod]
        public void Mask_TwoCharInput_ShouldReturnBullets()
        {
            var sp = new SecretProtector(TestKeyBase64);
            Assert.AreEqual("••••", sp.Mask("ab"));
        }

        [TestMethod]
        public void Mask_FourCharInput_ShouldReturnBullets()
        {
            var sp = new SecretProtector(TestKeyBase64);
            Assert.AreEqual("••••", sp.Mask("ABCD"));
        }

        [TestMethod]
        public void Mask_NineCharInput_ShouldShowLastFourChars()
        {
            var sp = new SecretProtector(TestKeyBase64);
            Assert.AreEqual("••••F123", sp.Mask("ABCDEF123"));
        }

        [TestMethod]
        public void Mask_FiveCharInput_ShouldShowLastFourChars()
        {
            var sp = new SecretProtector(TestKeyBase64);
            // "ABXYZ" (5 chars) → last 4 = "BXYZ"
            Assert.AreEqual("••••BXYZ", sp.Mask("ABXYZ"));
        }

        // ==================== RedactText ====================

        [TestMethod]
        public void RedactText_BearerToken_ShouldBeRedacted()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string input = "Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.secret.token";
            string result = sp.RedactText(input);

            Assert.IsFalse(result.Contains("eyJhbGciOiJIUzI1NiJ9"), "Bearer token value must be redacted");
            Assert.IsTrue(result.Contains("••••"), "Result must contain mask marker");
        }

        [TestMethod]
        public void RedactText_TokenEquals_ShouldBeRedacted()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string input = "Calling API with token=abc123secret";
            string result = sp.RedactText(input);

            Assert.IsFalse(result.Contains("abc123secret"), "Token value must be redacted");
            Assert.IsTrue(result.Contains("••••"));
        }

        [TestMethod]
        public void RedactText_JsonPassword_ShouldBeRedacted()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string input = "{\"password\":\"p@ss\"}";
            string result = sp.RedactText(input);

            Assert.IsFalse(result.Contains("p@ss"), "Password value must be redacted");
            Assert.IsTrue(result.Contains("••••"));
        }

        [TestMethod]
        public void RedactText_JsonTokenApi_ShouldBeRedacted()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string input = "{\"TokenApi\":\"abc-def-123\"}";
            string result = sp.RedactText(input);

            Assert.IsFalse(result.Contains("abc-def-123"), "TokenApi value must be redacted");
            Assert.IsTrue(result.Contains("••••"));
        }

        [TestMethod]
        public void RedactText_HarmlessInput_ShouldBeUnchanged()
        {
            var sp = new SecretProtector(TestKeyBase64);
            string input = "Hello World, nothing sensitive here. Count = 42.";
            string result = sp.RedactText(input);

            Assert.AreEqual(input, result);
        }

        [TestMethod]
        public void RedactText_NullInput_ShouldReturnNull()
        {
            var sp = new SecretProtector(TestKeyBase64);
            Assert.IsNull(sp.RedactText(null));
        }

        // ==================== Helper ====================

        /// <summary>
        /// Tái tạo PBKDF2-v1 hash (10000 vòng SHA1, 36 bytes = 16 salt + 20 hash)
        /// để kiểm thử tương thích ngược mà không phụ thuộc vào HashPassword() mới.
        /// </summary>
        private static string ComputeV1Hash(string password)
        {
            byte[] salt = new byte[16]; // all zeros for determinism in tests
            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 10000))
            {
                byte[] hash = pbkdf2.GetBytes(20);
                byte[] hashBytes = new byte[36];
                Array.Copy(salt, 0, hashBytes, 0, 16);
                Array.Copy(hash, 0, hashBytes, 16, 20);
                return Convert.ToBase64String(hashBytes);
            }
        }
    }
}
