using Common.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Configuration;

namespace BVTL.Tests
{
    [TestClass]
    public class TelegramConfigTests
    {
        private const string BotTokenKey = "TelegramBotToken";
        private const string ChatIdsKey = "TelegramDefaultChatIds";

        [TestMethod]
        public void TryGetBotToken_WhenKeyAbsent_ReturnsFalseAndNullToken()
        {
            var original = ConfigurationManager.AppSettings[BotTokenKey];
            ConfigurationManager.AppSettings.Remove(BotTokenKey);
            try
            {
                bool result = TelegramConfig.TryGetBotToken(out string token);
                Assert.IsFalse(result, "Khi không có key TelegramBotToken, TryGetBotToken phải trả false.");
                Assert.IsNull(token, "Token phải là null khi key không tồn tại.");
            }
            finally
            {
                if (original != null) ConfigurationManager.AppSettings.Set(BotTokenKey, original);
            }
        }

        [TestMethod]
        public void TryGetBotToken_WhenKeyPresent_ReturnsTrueAndToken()
        {
            var original = ConfigurationManager.AppSettings[BotTokenKey];
            ConfigurationManager.AppSettings.Set(BotTokenKey, "test_token_value");
            try
            {
                bool result = TelegramConfig.TryGetBotToken(out string token);
                Assert.IsTrue(result, "Khi có TelegramBotToken hợp lệ, TryGetBotToken phải trả true.");
                Assert.AreEqual("test_token_value", token);
            }
            finally
            {
                if (original != null) ConfigurationManager.AppSettings.Set(BotTokenKey, original);
                else ConfigurationManager.AppSettings.Remove(BotTokenKey);
            }
        }

        [TestMethod]
        public void GetDefaultChatIds_WhenKeyAbsent_ReturnsEmptyList()
        {
            var original = ConfigurationManager.AppSettings[ChatIdsKey];
            ConfigurationManager.AppSettings.Remove(ChatIdsKey);
            try
            {
                var result = TelegramConfig.GetDefaultChatIds();
                Assert.AreEqual(0, result.Count, "Khi không có key TelegramDefaultChatIds, danh sách phải rỗng.");
            }
            finally
            {
                if (original != null) ConfigurationManager.AppSettings.Set(ChatIdsKey, original);
            }
        }

        [TestMethod]
        public void GetDefaultChatIds_WhenKeyPresent_ReturnsCorrectList()
        {
            var original = ConfigurationManager.AppSettings[ChatIdsKey];
            ConfigurationManager.AppSettings.Set(ChatIdsKey, "123,456;789");
            try
            {
                var result = TelegramConfig.GetDefaultChatIds();
                Assert.AreEqual(3, result.Count);
                CollectionAssert.Contains(result, "123");
                CollectionAssert.Contains(result, "456");
                CollectionAssert.Contains(result, "789");
            }
            finally
            {
                if (original != null) ConfigurationManager.AppSettings.Set(ChatIdsKey, original);
                else ConfigurationManager.AppSettings.Remove(ChatIdsKey);
            }
        }

        [TestMethod]
        public void TryGetBotToken_WhenKeyEmpty_ReturnsFalse()
        {
            var original = ConfigurationManager.AppSettings[BotTokenKey];
            ConfigurationManager.AppSettings.Set(BotTokenKey, "   ");
            try
            {
                bool result = TelegramConfig.TryGetBotToken(out string token);
                Assert.IsFalse(result, "Khi TelegramBotToken là chuỗi trắng, TryGetBotToken phải trả false.");
            }
            finally
            {
                if (original != null) ConfigurationManager.AppSettings.Set(BotTokenKey, original);
                else ConfigurationManager.AppSettings.Remove(BotTokenKey);
            }
        }
    }
}
