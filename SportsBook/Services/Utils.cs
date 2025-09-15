using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Globalization;

namespace SportsBook.Utils
{
    public static class DateHelper
    {
        /// <summary>คืนค่าเป็น ค.ศ. เสมอ (ถ้าเป็น พ.ศ. จะลบ 543 ปี)</summary>
        public static DateTime ToGregorian(DateTime d)
            => d.Year > 2200 ? d.AddYears(-543) : d;

        /// <summary>พยายาม parse string หลายรูปแบบ แล้วคืนเป็น ค.ศ.</summary>
        public static DateTime ParseUserDate(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) throw new ArgumentNullException(nameof(s));

            // 1) ISO จาก <input type="date">
            if (DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out var iso))
                return iso.Date;

            // 2) รูปแบบไทยทั่วไป (ยอมรับ พ.ศ.)
            var th = CultureInfo.GetCultureInfo("th-TH");
            if (DateTime.TryParse(s, th, DateTimeStyles.None, out var thDt))
                return ToGregorian(thDt.Date);

            // 3) สำรอง: en-GB dd/MM/yyyy
            var enGB = CultureInfo.GetCultureInfo("en-GB");
            if (DateTime.TryParseExact(s, "dd/MM/yyyy", enGB,
                                       DateTimeStyles.None, out var en))
                return en.Date;

            throw new FormatException("รูปแบบวันที่ไม่ถูกต้อง");
        }
    }
}
