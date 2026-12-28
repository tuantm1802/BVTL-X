using Common.Common;
using Common.ICommon;
using Data.InterfaceDA.MultiProject;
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
        private readonly ISyncGovernanceService _governance;
        private readonly ISecretProtector _secret;

        public TelegramNotifier(string chatId = null)
        {
            _chatId = chatId;
            _enabled = TelegramConfig.TryGetBotToken(out _botToken);
        }

        public TelegramNotifier(string chatId, ISyncGovernanceService governance, ISecretProtector secret = null)
        {
            _chatId = chatId;
            _governance = governance;
            _secret = secret ?? new SecretProtector();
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

        public async Task SendProjectMessageAsync(string maDuAn, string message)
        {
            if (!_enabled)
            {
                log.Warn("TelegramNotifier: Bỏ qua gửi thông báo do chưa cấu hình TelegramBotToken.");
                return;
            }

            // Always redact before sending to Telegram
            string safeMessage = _secret != null ? _secret.RedactText(message) : message;

            if (_governance == null)
            {
                await SendMessageAsync(safeMessage);
                return;
            }

            var routing = _governance.ResolveTelegramTargets(maDuAn);
            if (routing.Suppressed)
            {
                log.Info($"[TelegramNotifier] Per-project notify suppressed (cooldown) for MaDuAn={maDuAn}.");
                return;
            }

            if (routing.FromProjectConfig && routing.ChatIds.Count > 0)
            {
                foreach (var chatId in routing.ChatIds)
                {
                    await SendToSingleChatAsync(chatId, safeMessage);
                }
                if (routing.ConfigIds != null && routing.ConfigIds.Count > 0)
                {
                    _governance.MarkNotified(routing.ConfigIds, DateTime.Now);
                }
            }
            else
            {
                // Fallback to default chat ids
                var defaultIds = TelegramConfig.GetDefaultChatIds();
                foreach (var chatId in defaultIds)
                {
                    await SendToSingleChatAsync(chatId, safeMessage);
                }
            }
        }

        private string SanitizeError(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            string safe = !string.IsNullOrEmpty(_botToken) ? raw.Replace(_botToken, "***") : raw;
            return _secret != null ? _secret.RedactText(safe) : safe;
        }

        private async Task SendToSingleChatAsync(string chatId, string message)
        {
            using (HttpClient client = new HttpClient())
            {
                string url = $"https://api.telegram.org/bot{_botToken}/sendMessage";
                try
                {
                    var content = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        { "chat_id", chatId },
                        { "text", message ?? string.Empty }
                    });
                    HttpResponseMessage response = await client.PostAsync(url, content);
                    if (!response.IsSuccessStatusCode)
                    {
                        string errorMessage = await response.Content.ReadAsStringAsync();
                        log.Warn($"Telegram API error: {response.StatusCode} - {SanitizeError(errorMessage)}");
                    }
                }
                catch (Exception ex)
                {
                    log.Error($"TelegramNotifier: Lỗi gửi Telegram tới {chatId}: {SanitizeError(ex.Message)}");
                }
            }
        }
    }
}
