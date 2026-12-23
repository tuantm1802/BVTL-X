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

        // Overload không tham số — dùng ConfigurationManager.AppSettings (production)
        public static bool TryGetBotToken(out string botToken)
        {
            return TryGetBotToken(out botToken, null);
        }

        // Overload nhận reader — dùng cho unit test (truyền in-memory dictionary)
        public static bool TryGetBotToken(out string botToken, Func<string, string> reader)
        {
            var readSetting = reader ?? (key => ConfigurationManager.AppSettings[key]);
            botToken = readSetting("TelegramBotToken");
            if (string.IsNullOrWhiteSpace(botToken))
            {
                log.Warn("TelegramBotToken chưa được cấu hình trong appSettings. Bỏ qua gửi Telegram.");
                botToken = null;
                return false;
            }
            return true;
        }

        // Overload không tham số — dùng ConfigurationManager.AppSettings (production)
        public static List<string> GetDefaultChatIds()
        {
            return GetDefaultChatIds(null);
        }

        // Overload nhận reader — dùng cho unit test
        public static List<string> GetDefaultChatIds(Func<string, string> reader)
        {
            var readSetting = reader ?? (key => ConfigurationManager.AppSettings[key]);
            var raw = readSetting("TelegramDefaultChatIds");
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
