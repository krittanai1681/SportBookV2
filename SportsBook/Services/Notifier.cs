using System;
using System.Data;
using System.Data.SqlClient;
using SportsBook.Data;

namespace SportsBook.Services
{
    public static class Notifier
    {
        private static DataRow Config()
        {
            var dt = Db.Query("SELECT TOP 1 * FROM NotificationSettings ORDER BY Id");
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        private static void SendIfEnabled(DataRow cfg, string key, string message)
        {
            if (cfg == null) return;
            if (Convert.ToInt32(cfg["IsEnabled"]) != 1) return;

            // key: Register/AddUser/Payment/Booking/Cancel
            if (Convert.ToInt32(cfg[$"{key}Enabled"]) != 1) return;

            string token = Convert.ToString(cfg[$"{key}Token"]);
            string chat = Convert.ToString(cfg[$"{key}ChatId"]);
            if (string.IsNullOrWhiteSpace(token)) token = Convert.ToString(cfg["DefaultToken"]);
            if (string.IsNullOrWhiteSpace(chat)) chat = Convert.ToString(cfg["DefaultChatId"]);

            TelegramService.Send(token, chat, message);
        }

        public static void Register(string fullName, string email)
        {
            var cfg = Config();
            var msg = $"[สมัครสมาชิก]\nชื่อ: {fullName}\nอีเมล: {email}\nเวลา: {DateTime.Now:yyyy-MM-dd HH:mm}";
            SendIfEnabled(cfg, "Register", msg);
        }

        public static void AddUser(string fullName, string email, string role)
        {
            var cfg = Config();
            var msg = $"[เพิ่มผู้ใช้งาน]\nชื่อ: {fullName}\nอีเมล: {email}\nบทบาท: {role}\nเวลา: {DateTime.Now:yyyy-MM-dd HH:mm}";
            SendIfEnabled(cfg, "AddUser", msg);
        }

        public static void Booking(int bookingId, string court, DateTime date, TimeSpan st, TimeSpan en, string FullName, decimal amount)
        {
            var cfg = Config();
            var msg = $"[จองสนาม]\nสนาม: {court}\nวันที่: {date:yyyy-MM-dd}\nเวลา: {st:hh\\:mm}-{en:hh\\:mm}\nผู้จอง: {FullName}\nยอด: {amount:N2}\nหมายเลขการจอง: #{bookingId}";
            SendIfEnabled(cfg, "Booking", msg);
        }

        public static void Payment(int bookingId, string who, string note = "อัปโหลดสลิป/ชำระแล้ว")
        {
            var cfg = Config();
            var msg = $"[ชำระเงิน]\nการจอง: #{bookingId}\nโดย: {who}\nรายละเอียด: {note}\nเวลา: {DateTime.Now:yyyy-MM-dd HH:mm}";
            SendIfEnabled(cfg, "Payment", msg);
        }

        public static void Cancel(int bookingId, string who)
        {
            var cfg = Config();
            var msg = $"[ยกเลิกการจอง]\nการจอง: #{bookingId}\nโดย: {who}\nเวลา: {DateTime.Now:yyyy-MM-dd HH:mm}";
            SendIfEnabled(cfg, "Cancel", msg);
        }
    }
}
