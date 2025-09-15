using System;
using System.Collections.Specialized;
using System.Net;
using System.Text;

namespace SportsBook.Services
{
    public static class TelegramService
    {
        public static void Send(string token, string chatId, string text)
        {
            if (string.IsNullOrWhiteSpace(token) ||
                string.IsNullOrWhiteSpace(chatId) ||
                string.IsNullOrWhiteSpace(text)) return;

            try
            {
                var url = $"https://api.telegram.org/bot{token}/sendMessage";
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    var data = new NameValueCollection
                    {
                        ["chat_id"] = chatId,
                        ["text"] = text
                        // ["parse_mode"] = "HTML" // เปิดได้ถ้าจะใช้ตัวหนา/ลิงก์ ฯลฯ
                    };
                    wc.UploadValues(url, "POST", data);
                }
            }
            catch { /* ไม่ให้ระบบหลักล้ม */ }
        }
    }
}
