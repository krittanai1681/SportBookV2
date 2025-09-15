using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SportsBook.Services
{
    public class ThaiQrInfo
    {
        public string RawPayload { get; set; }
        public bool IsPromptPay { get; set; }
        public string CountryCode { get; set; } // tag 58
        public string Currency { get; set; } // tag 53 (764)
        public decimal? Amount { get; set; } // tag 54
        public string BillNumber { get; set; } // 62.01 (ถ้ามี)
    }

    public static class ThaiQr
    {
        // EMV TLV parser
        public static Dictionary<string, string> ParseTlv(string s)
        {
            var dict = new Dictionary<string, string>();
            int i = 0;
            while (i + 4 <= s.Length)
            {
                string tag = s.Substring(i, 2); i += 2;
                int len = int.Parse(s.Substring(i, 2)); i += 2;
                if (i + len > s.Length) break;
                string val = s.Substring(i, len); i += len;
                dict[tag] = val;
            }
            return dict;
        }

        // CRC-16/CCITT (0x1021), initial 0xFFFF
        public static string Crc16(string s)
        {
            ushort poly = 0x1021;
            ushort crc = 0xFFFF;
            foreach (char c in s)
            {
                crc ^= (ushort)(c << 8);
                for (int i = 0; i < 8; i++)
                    crc = (ushort)(((crc & 0x8000) != 0) ? ((crc << 1) ^ poly) : (crc << 1));
            }
            return crc.ToString("X4");
        }

        public static bool ValidateCrc(string payload)
        {
            // คำนวณจากทั้งหมดจนถึง "6304" (ไม่รวมค่าหลัง 6304)
            int idx = payload.IndexOf("6304", StringComparison.Ordinal);
            if (idx < 0 || idx + 8 > payload.Length) return false;
            string dataForCrc = payload.Substring(0, idx + 4); // รวม "6304"
            string crcGiven = payload.Substring(idx + 4, 4).ToUpperInvariant();
            string crcCalc = Crc16(dataForCrc);
            return crcGiven == crcCalc;
        }

        public static ThaiQrInfo Decode(string payload)
        {
            var tlv = ParseTlv(payload);
            var info = new ThaiQrInfo { RawPayload = payload };

            // 53=Currency, 54=Amount, 58=Country, 62=Additional Data (sub-TLV)
            tlv.TryGetValue("53", out string cur);
            tlv.TryGetValue("54", out string amt);
            tlv.TryGetValue("58", out string ctry);
            info.Currency = cur;
            info.CountryCode = ctry;
            if (decimal.TryParse(amt, out decimal d)) info.Amount = d;

            // Merchant Account Info อยู่ที่ 26–51; หา AID= A000000727
            bool isPp = false;
            foreach (var kv in tlv.Where(k => int.TryParse(k.Key, out int tag) && tag >= 26 && tag <= 51))
            {
                var sub = ParseTlv(kv.Value);
                if (sub.TryGetValue("00", out string aid) && aid == "A000000727")
                    isPp = true;
            }
            info.IsPromptPay = isPp;

            // Additional Data: tag 62; sub 01=Bill Number (ถ้า QR ของเราฝัง)
            if (tlv.TryGetValue("62", out string add))
            {
                var sub = ParseTlv(add);
                if (sub.TryGetValue("01", out string bill)) info.BillNumber = bill;
            }
            return info;
        }

        public static byte[] Sha256(string s)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
        }
    }
}
