using Common.Common;
using log4net;
using System;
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
            if (!_enabled || string.IsNullOrWhiteSpace(_chatId))
            {
                log.Warn("TelegramNotifier: Bỏ qua gửi thông báo do chưa cấu hình TelegramBotToken hoặc chatId.");
                return;
            }

            using (HttpClient client = new HttpClient())
            {
                string url = $"https://api.telegram.org/bot{_botToken}/sendMessage?chat_id={_chatId}&text={Uri.EscapeDataString(message)}";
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
                    log.Error($"TelegramNotifier: Lỗi gửi Telegram: {ex.Message}");
                }
            }
        }
    }
}
