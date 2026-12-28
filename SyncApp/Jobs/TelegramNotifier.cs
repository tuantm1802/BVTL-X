using System;
using System.Net.Http;
using System.Threading.Tasks;

public class TelegramNotifier
{
    private readonly string _botToken;
    private readonly string _chatId;

    public TelegramNotifier(string botToken = null, string chatId = null)
    {
        _botToken = botToken;
        _chatId = chatId;
    }

    public async Task SendMessageAsync(string message)
    {
        if (string.IsNullOrWhiteSpace(_botToken) || string.IsNullOrWhiteSpace(_chatId))
        {
            Console.WriteLine("[TelegramNotifier] BotToken hoặc ChatId chưa được cấu hình. Bỏ qua gửi.");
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
                    Console.Error.WriteLine($"Telegram API error: {response.StatusCode} - {errorMessage}");
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Failed to send Telegram message: {ex.Message}");
            }
        }
    }
}
