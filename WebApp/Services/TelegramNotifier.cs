using Common.Common;
using log4net;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

namespace WebApp.Services
{
    public class TelegramNotifier
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(TelegramNotifier));
        private readonly string _botToken;
        private readonly string _chatId;
        private readonly bool _enabled;

        public TelegramNotifier(string chatId = null)
        {
            _chatId = chatId;
            _enabled = TelegramConfig.TryGetBotToken(out _botToken);
        }

        public async Task SendMessageAsync(string message)
        {
            if (!_enabled)
            {
                log.Warn("TelegramNotifier: Bỏ qua gửi thông báo do chưa cấu hình TelegramBotToken.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(_chatId))
            {
                await SendToSingleChatAsync(_chatId, message);
            }
            else
            {
                // Fallback: gửi lần lượt tới tất cả chatId mặc định từ TelegramConfig
                var chatIds = TelegramConfig.GetDefaultChatIds();
                if (chatIds.Count == 0)
                {
                    log.Warn("TelegramNotifier: Không có chatId và TelegramDefaultChatIds chưa được cấu hình. Bỏ qua gửi.");
                    return;
                }
                foreach (var id in chatIds)
                {
                    await SendToSingleChatAsync(id, message);
                }
            }
        }

        private async Task SendToSingleChatAsync(string chatId, string message)
        {
            using (HttpClient client = new HttpClient())
            {
                string url = $"https://api.telegram.org/bot{_botToken}/sendMessage?chat_id={chatId}&text={Uri.EscapeDataString(message)}";
                try
                {
                    HttpResponseMessage response = await client.GetAsync(url);
                    if (!response.IsSuccessStatusCode)
                    {
                        string errorMessage = await response.Content.ReadAsStringAsync();
                        log.Warn($"Telegram API error: {response.StatusCode} - {errorMessage}");
                    }
                }
                catch (Exception ex)
                {
                    log.Error($"TelegramNotifier: Lỗi gửi Telegram tới {chatId}: {ex.Message}");
                }
            }
        }
    }
}
