using log4net;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;

namespace Common.Common
{
    public static class TelegramConfig
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(TelegramConfig));

        public static bool TryGetBotToken(out string botToken)
        {
            botToken = ConfigurationManager.AppSettings["TelegramBotToken"];
            if (string.IsNullOrWhiteSpace(botToken))
            {
                log.Warn("TelegramBotToken chưa được cấu hình trong appSettings. Bỏ qua gửi Telegram.");
                botToken = null;
                return false;
            }
            return true;
        }

        public static List<string> GetDefaultChatIds()
        {
            var raw = ConfigurationManager.AppSettings["TelegramDefaultChatIds"];
            if (string.IsNullOrWhiteSpace(raw))
            {
                log.Warn("TelegramDefaultChatIds chưa được cấu hình trong appSettings. Danh sách chat rỗng.");
                return new List<string>();
            }
            return raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                      .Select(x => x.Trim())
                      .Where(x => !string.IsNullOrEmpty(x))
                      .ToList();
        }
    }
}
