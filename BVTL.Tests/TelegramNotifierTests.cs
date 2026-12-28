using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Threading.Tasks;
using WebApp.Services;

namespace BVTL.Tests
{
    /// <summary>
    /// Kiểm tra TelegramNotifier — đặc biệt là fallback sang GetDefaultChatIds() khi chatId == null.
    /// Các test dưới đây xác nhận fail-safe: không throw khi token/chatIds chưa cấu hình.
    /// </summary>
    [TestClass]
    public class TelegramNotifierTests
    {
        [TestMethod]
        public async Task SendMessageAsync_WhenNoChatIdAndNoConfig_DoesNotThrow()
        {
            // Arrange: notifier không có chatId, môi trường test không có TelegramBotToken
            // => _enabled = false => không gửi HTTP, không throw
            var notifier = new TelegramNotifier(null);

            // Act & Assert: phải hoàn thành mà không ném ngoại lệ
            await notifier.SendMessageAsync("test message fallback");
        }

        [TestMethod]
        public async Task SendMessageAsync_WhenChatIdProvided_DoesNotThrow()
        {
            // Arrange: notifier có chatId cụ thể nhưng không có token cấu hình
            // => _enabled = false => không gửi HTTP, không throw
            var notifier = new TelegramNotifier("123456789");

            // Act & Assert
            await notifier.SendMessageAsync("test message with explicit chatId");
        }

        [TestMethod]
        public void Constructor_WithNullChatId_DoesNotThrow()
        {
            // Xác nhận constructor không ném khi chatId = null
            var notifier = new TelegramNotifier();
            Assert.IsNotNull(notifier);
        }
    }
}
