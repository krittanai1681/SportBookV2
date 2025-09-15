// SlipVerifier.cs
using System;
using System.Data.SqlClient;
using System.Drawing;
using System.IO;
using SportsBook.Data;
using ZXing;

namespace SportsBook.Services
{
    public static class SlipVerifier
    {
        private static readonly string[] BANK_HOSTS = new[] {
            "krungthai.com","ktbnetbank.com",
            "kbank.co.th","kasikornbank.com",
            "scb.co.th","bangkokbank.com","bbl.co.th",
            "krungsri.com","uob.co.th","ttb.co.th","gsb.or.th","cimbthai.com","kkpfg.com"
        };

        public class Result
        {
            public bool Ok { get; set; }
            public string Error { get; set; }
            public ThaiQrInfo Info { get; set; }
            public byte[] QrHash { get; set; }
            public string SlipType { get; set; } // 'EMV' | 'BANK_URL'
        }

        // ===== ปรับซิกเนเจอร์ของ Verify =====
        //public static Result Verify(
        //    Stream imageStream,
        //    int bookingId,
        //    decimal expectedAmount,
        //    bool allowBankSlipUrl = true,
        //    bool requireAmountMatch = true,
        //    bool allowAnyHttpsBankSlipUrl = false)   // << เพิ่มพารามิเตอร์นี้
        //{
        //    string payload = DecodeQr(imageStream);
        //    if (string.IsNullOrWhiteSpace(payload))
        //        return Fail("ไม่พบ QR บนสลิป");

        //    // ... (ส่วนตรวจ EMV เหมือนเดิม)

        //    // ===== Fallback: ลิงก์ยืนยันของธนาคาร =====
        //    if (allowBankSlipUrl && Uri.TryCreate(payload, UriKind.Absolute, out var uri))
        //    {
        //        var host = uri.Host.ToLowerInvariant();
        //        if (IsBankHost(host) || (allowAnyHttpsBankSlipUrl && uri.Scheme == Uri.UriSchemeHttps))
        //        {
        //            return new Result
        //            {
        //                Ok = true,
        //                Info = new ThaiQrInfo { RawPayload = payload, IsPromptPay = false },
        //                QrHash = ThaiQr.Sha256(payload),
        //                SlipType = "BANK_URL"
        //            };
        //        }
        //        return Fail("QR เป็นลิงก์จาก " + host + " ซึ่งยังไม่อยู่ในรายการที่อนุญาต");
        //    }

        //    return Fail("QR ไม่ใช่ Thai QR และไม่ใช่ลิงก์ยืนยันจากธนาคารที่รองรับ");
        //}

        // ===== ปรับซิกเนเจอร์ของ Verify =====

        public static Result Verify(
    Stream imageStream,
    int bookingId,
    decimal expectedAmount,
    bool allowBankSlipUrl = true,
    bool requireAmountMatch = true,
    bool allowAnyHttpsBankSlipUrl = false,
    bool allowAnyDecodedTextSlip = false)     // << ใหม่
        {
            string payload = DecodeQr(imageStream);
            if (string.IsNullOrWhiteSpace(payload))
                return Fail("ไม่พบ QR บนสลิป");

            // ... (บล็อกตรวจ EMV เหมือนเดิม)

            // 2) Fallback: ลิงก์ธนาคาร (คงไว้)
            if (allowBankSlipUrl && Uri.TryCreate(payload, UriKind.Absolute, out var uri))
            {
                var host = uri.Host.ToLowerInvariant();
                if (IsBankHost(host) || (allowAnyHttpsBankSlipUrl && uri.Scheme == Uri.UriSchemeHttps))
                {
                    return new Result
                    {
                        Ok = true,
                        Info = new ThaiQrInfo { RawPayload = payload, IsPromptPay = false },
                        QrHash = ThaiQr.Sha256(payload),
                        SlipType = "BANK_URL"
                    };
                }
                // ถ้าไม่อยู่ใน whitelist จะไปต่อดูข้อ 3
            }

            // 3) Fallback: ข้อความรหัสอ้างอิงธนาคาร
            if (allowAnyDecodedTextSlip && LooksLikeBankReference(payload))
            {
                return new Result
                {
                    Ok = true,
                    Info = new ThaiQrInfo { RawPayload = payload, IsPromptPay = false },
                    QrHash = ThaiQr.Sha256(payload),
                    SlipType = "BANK_REF"
                };
            }

            return Fail("QR ไม่ใช่ Thai QR และไม่ใช่ลิงก์/รหัสอ้างอิงจากธนาคารที่รองรับ");
        }




        private static readonly string[] BANK_DOMAINS = new[] {
    // Krungthai
    "krungthai.com","ktbnetbank.com","ktb.co.th","mobileapp.krungthai.com","krungthai.page.link",
    // Kasikorn
    "kbank.co.th","kasikornbank.com","kplus.page.link",
    // SCB
    "scb.co.th","scbeasy.com","scb.page.link",
    // BBL
    "bangkokbank.com","bbl.co.th",
    // Krungsri / BAY
    "krungsri.com","bayocc.com","krungsri.page.link",
    // อื่น ๆ
    "uob.co.th","ttb.co.th","gsb.or.th","cimbthai.com","kkpfg.com"
};
        private static bool IsBankHost(string host)
        {
            host = (host ?? "").ToLowerInvariant();
            foreach (var d in BANK_DOMAINS)
                if (host == d || host.EndsWith("." + d)) return true;
            if (host.EndsWith(".page.link")) return true; // ดีปลิงก์
            return false;
        }

        private static Result Fail(string msg) => new Result { Ok = false, Error = msg };

        private static string DecodeQr(Stream s)
        {
            using (var img = System.Drawing.Image.FromStream(s, true, true))
            using (var bmp = new System.Drawing.Bitmap(img))
            {
                var opts = new ZXing.Common.DecodingOptions
                {
                    TryHarder = true,
                    PossibleFormats = new[] { ZXing.BarcodeFormat.QR_CODE }
                };
                var reader = new ZXing.BarcodeReader { AutoRotate = true, TryInverted = true, Options = opts };
                var res = reader.Decode(bmp);
                if (res != null) return res.Text;

                // upscale 2x แล้วลองใหม่ (ช่วยกรณีรูปเล็ก/เบลอ)
                using (var big = new System.Drawing.Bitmap(bmp, bmp.Width * 2, bmp.Height * 2))
                {
                    res = reader.Decode(big);
                    return res?.Text;
                }
            }
        }

        private static bool LooksLikeBankReference(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();

            // รูปแบบอักษร a-z0-9/-/_ ความยาวพอควร
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^[A-Za-z0-9\-_]{8,64}$"))
                return true;

            // มีคีย์ ref / reference / transid / trace=xxx
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"(ref|refno|reference|trans(|id)|trace)\s*[:=]\s*[A-Za-z0-9\-_]{6,}", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return true;

            // มีคำว่า “รหัสอ้างอิง” แล้วตามด้วยรหัส
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"รหัสอ้างอิง\s*[A-Za-z0-9\-_]{6,}"))
                return true;

            return false;
        }


    }
}
