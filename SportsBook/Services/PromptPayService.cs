using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text;
using SportsBook.Data;
using QRCoder;
using System.Linq;

namespace SportsBook.Services
{
    public static class PromptPayService
    {
        private static DataRow GetSettings()
        {
            var dt = Db.Query("SELECT TOP 1 * FROM PromptPaySettings ORDER BY Id");
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        public static bool IsEnabled()
        {
            var r = GetSettings();
            return r != null && Convert.ToInt32(r["IsEnabled"]) == 1;
        }

        // แปลงมือถือ 08xxxxxxxx -> 0066xxxxxxxxx
        private static string DigitsOnly(string s) => new string((s ?? "").Where(char.IsDigit).ToArray());


        public static bool TryNormalizeAccount(string type, string raw, out string normalized, out string error)
        {
            normalized = null; error = null;
            string d = DigitsOnly(raw);

            switch ((type ?? "MOBILE").ToUpperInvariant())
            {
                case "MOBILE":
                    if (d.StartsWith("0066") && d.Length == 13) normalized = d;
                    else if (d.StartsWith("66") && d.Length == 11) normalized = "00" + d;
                    else if (d.StartsWith("0") && d.Length == 10) normalized = "0066" + d.Substring(1);
                    else { error = "มือถือไม่ถูกต้อง: ใส่ 0XXXXXXXXX หรือ 0066XXXXXXXXX"; return false; }
                    break;

                case "NATIONAL_ID":
                case "TAX_ID":
                    if (d.Length == 13) normalized = d;
                    else { error = "เลข 13 หลักเท่านั้น"; return false; }
                    break;

                case "EWALLET":
                    if (d.Length == 15) normalized = d;
                    else { error = "e-Wallet ต้องยาว 15 หลัก"; return false; }
                    break;

                default:
                    error = "AccountType ไม่ถูกต้อง"; return false;
            }
            return true;
        }

        // --- ALIAS สำหรับโค้ดเดิม ---
        public static string NormalizeAccountId(string type, string raw)
        {
            return TryNormalizeAccount(type, raw, out var normalized, out var _)
                   ? normalized
                   : null; // ถ้าอยากบังคับให้ error ชัด ๆ เปลี่ยนเป็น: throw new ArgumentException("Account ID ไม่ถูกต้อง");
        }
        // สร้าง EMV TLV
        private static string TLV(string tag, string value)
        {
            if (value == null) value = "";
            return tag + value.Length.ToString("00") + value;
        }

        // CRC-16/CCITT
        private static string Crc16(string s)
        {
            ushort poly = 0x1021, crc = 0xFFFF;
            foreach (char c in s)
            {
                crc ^= (ushort)(c << 8);
                for (int i = 0; i < 8; i++)
                    crc = (ushort)(((crc & 0x8000) != 0) ? ((crc << 1) ^ poly) : (crc << 1));
            }
            return crc.ToString("X4");
        }

        // สร้าง payload Thai QR (PromptPay)
        public static string BuildPayload(decimal amount, int? bookingId = null)
        {

            var r = GetSettings(); if (r == null || Convert.ToInt32(r["IsEnabled"]) != 1) return null;

            string type = Convert.ToString(r["AccountType"]);
            string rawId = Convert.ToString(r["AccountId"]);

            if (!TryNormalizeAccount(type, rawId, out string id, out _))
                return null; // หรือโยน error แล้วไปแจ้งใน View

            id = NormalizeAccountId(type, id);

            string name = Convert.ToString(r["MerchantName"]);
            string city = Convert.ToString(r["MerchantCity"]);
            bool dynamic = Convert.ToInt32(r["UseDynamic"]) == 1;
            bool embed = Convert.ToInt32(r["EmbedBookingId"]) == 1;

            var sb = new StringBuilder();
            sb.Append(TLV("00", "01"));                   // Payload Format
            sb.Append(TLV("01", dynamic ? "12" : "11"));  // POI Method

            // Merchant Account Info (ใช้แท็ก 29; ภายใน 00=AID, 01=บัญชี)

            const string AID_PROMPTPAY_CREDIT = "A000000677010111"; // BOT Thai QR – Credit Transfer
            string mai = TLV("00", AID_PROMPTPAY_CREDIT) + TLV("01", id);



            sb.Append(TLV("29", mai));

            sb.Append(TLV("52", "0000"));                 // MCC
            sb.Append(TLV("53", "764"));                  // THB
            if (amount > 0) sb.Append(TLV("54", amount.ToString("0.00", CultureInfo.InvariantCulture)));
            sb.Append(TLV("58", "TH"));                   // Country
            if (!string.IsNullOrWhiteSpace(name)) sb.Append(TLV("59", name.Length > 25 ? name.Substring(0, 25) : name));
            if (!string.IsNullOrWhiteSpace(city)) sb.Append(TLV("60", city.Length > 15 ? city.Substring(0, 15) : city));

            // Additional Data: 62.01 = Bill Number (ฝังเลขการจอง)
            if (embed && bookingId.HasValue)
            {
                string add = TLV("01", bookingId.Value.ToString());
                sb.Append(TLV("62", add));
            }

            string noCrc = sb.ToString() + "6304";        // 63 = CRC
            return noCrc + Crc16(noCrc);
        }

        public static byte[] BuildQrPng(decimal amount, int? bookingId = null, int pixels = 320)
        {
            string payload = BuildPayload(amount, bookingId);
            if (string.IsNullOrEmpty(payload)) return null;

            var gen = new QRCodeGenerator();
            var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data);
            return png.GetGraphic(pixels); // image/png
        }
    }
}
