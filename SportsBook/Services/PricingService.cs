using System;
using System.Data;
using System.Data.SqlClient;
using SportsBook.Data;

namespace SportsBook.Services
{
    public static class PricingService
    {
        public static decimal CalculateAmount(int courtId, DateTime date, TimeSpan start, TimeSpan end)
        {
            if (end <= start) return 0m;
            // ดึง tier ที่เกี่ยวข้องเรียงตามเวลา
            var sql = @"SELECT StartTime, EndTime, PricePerHour
FROM CourtPricing
WHERE CourtId=@cid AND IsDeleted=0
AND NOT(@End <= StartTime OR EndTime <= @Start)
ORDER BY StartTime";
            var dt = Db.Query(sql,
            new SqlParameter("@cid", courtId),
            new SqlParameter("@Start", start),
            new SqlParameter("@End", end));


            if (dt.Rows.Count == 0) return 0m;


            decimal total = 0m;
            var cur = start;
            foreach (System.Data.DataRow r in dt.Rows)
            {
                var ts = (TimeSpan)r["StartTime"]; var te = (TimeSpan)r["EndTime"]; var rate = Convert.ToDecimal(r["PricePerHour"]);
                // ตัดให้เหลือช่วงซ้อนจริง
                var s = cur > ts ? cur : ts; // max(cur, tier.start)
                var e = end < te ? end : te; // min(end, tier.end)
                if (e > s)
                {
                    var mins = (decimal)(e - s).TotalMinutes;
                    total += rate * (mins / 60m);
                    cur = e;
                }
                if (cur >= end) break; // ครอบคลุมครบแล้ว
            }


            // ถ้ายังไม่ครอบคลุมทั้งช่วง แปลว่ามีช่องว่าง (ไม่มีราคา) ให้คืน 0 เพื่อให้ฝั่ง Controller แจ้งเตือน
            if (cur < end) return 0m;
            return decimal.Round(total, 2, MidpointRounding.AwayFromZero);
        }

        private static decimal GetPricePerHour(int courtId, TimeSpan t)
        {
            string sql = @"SELECT TOP 1 PricePerHour FROM CourtPricing
                           WHERE CourtId=@cid AND @t >= StartTime AND @t < EndTime AND IsDeleted=0
                           ORDER BY StartTime";
            var dt = Db.Query(sql,
                new SqlParameter("@cid", courtId),
                new SqlParameter("@t", t));
            if (dt.Rows.Count == 0) return 0m;
            return Convert.ToDecimal(dt.Rows[0][0]);
        }
    }
}
