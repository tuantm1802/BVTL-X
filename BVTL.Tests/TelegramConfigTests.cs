using Common.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;

namespace BVTL.Tests
{
    /// <summary>
    /// Kiểm tra TelegramConfig bằng in-memory dictionary reader — không gọi ConfigurationManager.AppSettings.Set/Remove.
    /// </summary>
    [TestClass]
    public class TelegramConfigTests
    {
        private static Func<string, string> MakeReader(Dictionary<string, string> settings)
        {
            return key => settings.ContainsKey(key) ? settings[key] : null;
        }

        [TestMethod]
        public void TryGetBotToken_WhenKeyAbsent_ReturnsFalseAndNullToken()
        {
            var reader = MakeReader(new Dictionary<string, string>());

            bool result = TelegramConfig.TryGetBotToken(out string token, reader);

            Assert.IsFalse(result, "Khi không có key TelegramBotToken, TryGetBotToken phải trả false.");
            Assert.IsNull(token, "Token phải là null khi key không tồn tại.");
        }

        [TestMethod]
        public void TryGetBotToken_WhenKeyPresent_ReturnsTrueAndToken()
        {
            var reader = MakeReader(new Dictionary<string, string>
            {
                { "TelegramBotToken", "test_token_value" }
            });

            bool result = TelegramConfig.TryGetBotToken(out string token, reader);

            Assert.IsTrue(result, "Khi có TelegramBotToken hợp lệ, TryGetBotToken phải trả true.");
            Assert.AreEqual("test_token_value", token);
        }

        [TestMethod]
        public void TryGetBotToken_WhenKeyEmpty_ReturnsFalse()
        {
            var reader = MakeReader(new Dictionary<string, string>
            {
                { "TelegramBotToken", "   " }
            });

            bool result = TelegramConfig.TryGetBotToken(out string token, reader);

            Assert.IsFalse(result, "Khi TelegramBotToken là chuỗi trắng, TryGetBotToken phải trả false.");
            Assert.IsNull(token);
        }

        [TestMethod]
        public void GetDefaultChatIds_WhenKeyAbsent_ReturnsEmptyList()
        {
            var reader = MakeReader(new Dictionary<string, string>());

            var result = TelegramConfig.GetDefaultChatIds(reader);

            Assert.AreEqual(0, result.Count, "Khi không có key TelegramDefaultChatIds, danh sách phải rỗng.");
        }

        [TestMethod]
        public void GetDefaultChatIds_WhenKeyPresent_ReturnsCorrectList()
        {
            var reader = MakeReader(new Dictionary<string, string>
            {
                { "TelegramDefaultChatIds", "123,456;789" }
            });

            var result = TelegramConfig.GetDefaultChatIds(reader);

            Assert.AreEqual(3, result.Count);
            CollectionAssert.Contains(result, "123");
            CollectionAssert.Contains(result, "456");
            CollectionAssert.Contains(result, "789");
        }

        [TestMethod]
        public void GetDefaultChatIds_WhenKeyEmpty_ReturnsEmptyList()
        {
            var reader = MakeReader(new Dictionary<string, string>
            {
                { "TelegramDefaultChatIds", "   " }
            });

            var result = TelegramConfig.GetDefaultChatIds(reader);

            Assert.AreEqual(0, result.Count, "Khi TelegramDefaultChatIds là chuỗi trắng, danh sách phải rỗng.");
        }
    }
}
