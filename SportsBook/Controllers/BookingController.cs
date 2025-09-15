using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text;
using System.Web.Mvc;
using SportsBook.Data;
using SportsBook.Models;
using SportsBook.Services;
using System.IO;
using System.Web;
using System.Web.Security;
using QRCoder;
using SportsBook.Utils;
using System.Linq;
namespace SportsBook.Controllers
{
    public class BookingController : Controller
    {

        [HttpGet]
        public ActionResult Index()
        {
            return RedirectToAction("History");
        }


        [HttpPost]
        public ActionResult Create(int courtId, DateTime date, string start, string end)
        {
            var auth = Request.Cookies["TBAuth"];
            if (auth == null) return RedirectToAction("Login", "Account");  // ต้องล็อกอิน

            int? uid = GetUserId(); if (uid == null) return RedirectToAction("Login", "Account");
            var st = TimeSpan.Parse(start);
            var en = TimeSpan.Parse(end);
            if (en <= st) { TempData["err"] = "ช่วงเวลาไม่ถูกต้อง"; return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") }); }

            // Check overlap
            string ov = @"SELECT COUNT(1) FROM Bookings
                           WHERE CourtId=@c AND CAST(BookingDate as date)=@d AND Status<>'ยกเลิก'
                             AND ((@st < EndTime) AND (@en > StartTime))";
            var count = (int)(Db.Scalar(ov,
                new SqlParameter("@c", courtId),
                new SqlParameter("@d", date.Date),
                new SqlParameter("@st", st),
                new SqlParameter("@en", en)) ?? 0);
            if (count > 0)
            {
                TempData["err"] = "ช่วงเวลาถูกจองแล้ว";
                return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") });
            }

            decimal amount = PricingService.CalculateAmount(courtId, date, st, en);
            string courtName = (string)Db.Scalar("SELECT CourtName FROM Courts WHERE CourtId=@id", new SqlParameter("@id", courtId));
            string promptPayId = System.Configuration.ConfigurationManager.AppSettings["PromptPayId"];
            //string payload = PromptPayService.CreatePayload(promptPayId, amount, ref1: Guid.NewGuid().ToString("N").Substring(0,10));
            var payload = PromptPayService.BuildPayload(amount, courtId);

            var vm = new BookingSummaryViewModel
            {
                CourtId = courtId,
                CourtName = courtName,
                Date = date.Date,
                Start = st,
                End = en,
                Amount = amount,
                PromptPayPayload = payload,
                PaymentMethod = "PromptPay"
            };
            TempData["bookingVm"] = vm;
            return View("Summary", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Confirm(int courtId, DateTime date, string start, string end, string paymentMethod)
        {
            int? uid = GetUserId(); if (uid == null) return RedirectToAction("Login", "Account");

            // 1) ตรวจให้อยู่ในเวลาเปิด–ปิดของสนาม
            var ci = Db.Query("SELECT OpenTime, CloseTime FROM Courts WHERE CourtId=@id",
            new SqlParameter("@id", courtId));
            if (ci.Rows.Count == 0) { TempData["Error"] = "ไม่พบสนาม"; return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") }); }
            var open = (TimeSpan)ci.Rows[0]["OpenTime"]; var close = (TimeSpan)ci.Rows[0]["CloseTime"];
            TimeSpan st = TimeSpan.Parse(start), en = TimeSpan.Parse(end);
            if (!(st >= open && en <= close))
            {
                TempData["Error"] = "เวลาจองต้องอยู่ภายในเวลาเปิด–ปิดสนาม";
                return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") });
            }


            // 2) กันชนกับการจองเดิม (ใช้เงื่อนไขช่วงทับซ้อน [Start,End) )
            string overlapSql = @"
                SELECT COUNT(1) FROM Bookings
                WHERE CourtId=@c AND BookingDate=@d AND Status NOT IN (N'ยกเลิก')
                AND (@s < EndTime) AND (StartTime < @e)";
            var conflict = Convert.ToInt32(Db.Scalar(overlapSql,
            new SqlParameter("@c", courtId),
            new SqlParameter("@d", date.Date),
            new SqlParameter("@s", st),
            new SqlParameter("@e", en)));
            if (conflict > 0) { TempData["Error"] = "เวลาที่เลือกถูกจองไปแล้ว"; return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") }); }


            // 3) คำนวณราคา (ถ้าระบุราคามาเองข้ามได้)
            var total = PricingService.CalculateAmount(courtId, date.Date, st, en);
            if (total <= 0) { TempData["Error"] = "ไม่พบช่วงราคาที่ครอบคลุมเวลาจองนี้"; return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") }); }


            var st2 = TimeSpan.Parse(start);
            var en2 = TimeSpan.Parse(end);
            decimal amount = PricingService.CalculateAmount(courtId, date, st2, en2);

            var dy = DateHelper.ToGregorian(date.Date);

            // Use stored procedure to create booking atomically (overlap-safe)
object idObj = null;
using (var cn = SportsBook.Data.Db.GetConnection())
using (var cmd = new System.Data.SqlClient.SqlCommand("dbo.sp_Bookings_Create", cn))
{
    cmd.CommandType = System.Data.CommandType.StoredProcedure;
    cmd.Parameters.AddWithValue("@UserId", uid.Value);
    cmd.Parameters.AddWithValue("@CourtId", courtId);
    cmd.Parameters.AddWithValue("@BookingDate", DateHelper.ToGregorian(date.Date));
    cmd.Parameters.AddWithValue("@StartTime", st2);
    cmd.Parameters.AddWithValue("@EndTime", en2);
    cmd.Parameters.AddWithValue("@TotalAmount", amount);
    cmd.Parameters.AddWithValue("@Discount", 0);
    cmd.Parameters.AddWithValue("@PaymentMethod", paymentMethod ?? "PromptPay");
    cmd.Parameters.AddWithValue("@PaymentRef", System.DBNull.Value);
    try
    {
        cn.Open();
        idObj = cmd.ExecuteScalar(); // SP returns SCOPE_IDENTITY()
    }
    catch (System.Data.SqlClient.SqlException ex) when (ex.Number == 50000)
    {
        TempData["Error"] = ex.Message;
        return RedirectToAction("Index", "Home", new { date = date.ToString("yyyy-MM-dd") });
    }
}
int bookingId = Convert.ToInt32(idObj);
            TempData["ok"] = "สร้างการจองแล้ว (รอชำระ)";

            SportsBook.Services.Notifier.Booking(bookingId, courtId.ToString(), date.Date, st, en, uid.ToString(), amount);
            //public static void Booking(int bookingId, string court, DateTime date, TimeSpan st, TimeSpan en, string FullName, decimal amount)
            return RedirectToAction("History");
        }

        private int? GetUserId()
        {
            var c = Request.Cookies["TBAuth"];
            if (c == null) return null;
            int id;
            if (int.TryParse(c["uid"], out id)) return id;
            return null;
        }

        private bool IsAdmin(int uid)
        {
            var c = Request.Cookies["TBAuth"];
            if (c != null)
            {
                var role = c["role"] ?? c["Role"];
                if (!string.IsNullOrEmpty(role) && role.Equals("admin", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            try
            {
                var obj = SportsBook.Data.Db.Scalar("SELECT IsAdmin FROM Users WHERE UserId=@u",
                            new SqlParameter("@u", uid));
                if (obj != null && obj != DBNull.Value) return Convert.ToBoolean(obj);
            }
            catch { /* ignore if column not exists */ }
            return false;
        }

        private DataTable GetHistoryData(int uid, bool isAdmin,
            DateTime? from, DateTime? to, string status, string FullName, string court, int? courtId)
        {
            var sb = new StringBuilder();
            sb.Append(@"
      SELECT  b.BookingId, b.BookingDate, b.StartTime, b.EndTime, b.Status, b.TotalAmount,
              ISNULL(c.CourtName,'') AS CourtName,
              u.FullName, 
              b.UserId,
              CASE WHEN b.SlipContent IS NOT NULL OR b.Slip IS NOT NULL THEN 1 ELSE 0 END AS HasSlip,
              b.PaidAt , b.Slip
      FROM Bookings b
      INNER JOIN Courts c ON c.CourtId = b.CourtId
      INNER JOIN Users  u ON u.UserId  = b.UserId
      WHERE 1=1 ");

            var ps = new List<SqlParameter>();

            if (!isAdmin) { sb.Append(" AND b.UserId=@u "); ps.Add(new SqlParameter("@u", uid)); }
            if (from.HasValue) { sb.Append(" AND b.BookingDate >= @from "); ps.Add(new SqlParameter("@from", from.Value.Date)); }
            if (to.HasValue) { sb.Append(" AND b.BookingDate <= @to "); ps.Add(new SqlParameter("@to", to.Value.Date)); }
            if (!string.IsNullOrEmpty(status)) { sb.Append(" AND b.Status = @status "); ps.Add(new SqlParameter("@status", status)); }
            if (!string.IsNullOrEmpty(FullName) && isAdmin)
            {
                sb.Append(" AND (u.UserName LIKE @booked OR u.FullName LIKE @booked) ");
                ps.Add(new SqlParameter("@booked", "%" + FullName + "%"));
            }
            if (courtId.HasValue) { sb.Append(" AND b.CourtId = @cid "); ps.Add(new SqlParameter("@cid", courtId.Value)); }
            else if (!string.IsNullOrEmpty(court))
            {
                sb.Append(" AND ISNULL(c.CourtName,'')  LIKE @cname ");
                ps.Add(new SqlParameter("@cname", "%" + court + "%"));
            }

            sb.Append(" ORDER BY b.BookingDate DESC, b.StartTime ");

            var dt = SportsBook.Data.Db.Query(sb.ToString(), ps.ToArray());

            if (!dt.Columns.Contains("StartAt")) dt.Columns.Add("StartAt", typeof(DateTime));
            if (!dt.Columns.Contains("CanCancel")) dt.Columns.Add("CanCancel", typeof(bool));

            foreach (DataRow r in dt.Rows)
            {
                var d = Convert.ToDateTime(r["BookingDate"]);
                var st = (r["StartTime"] is TimeSpan) ? (TimeSpan)r["StartTime"] : TimeSpan.Parse(r["StartTime"].ToString());
                var startAt = d.Date + st;
                r["StartAt"] = startAt;

                bool canCancel;
                if (isAdmin) canCancel = true;
                else
                {
                    var stStr = Convert.ToString(r["Status"]);
                    if (!string.IsNullOrEmpty(stStr) && stStr.Trim() == "ยกเลิก") canCancel = false;
                    else canCancel = (startAt - DateTime.Now).TotalMinutes > 60;
                }
                r["CanCancel"] = canCancel;
            }

            return dt;
        }
        [HttpGet]
        public ActionResult History(DateTime? from, DateTime? to, string status, string FullName, string court, int? courtId)
        {
            int? uid = GetUserId();
            if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid.Value);

            var dt = GetHistoryData(uid.Value, admin, from, to, status, FullName, court, courtId);

            // 1) map DataTable -> rows (strongly-typed)
            var rows = new List<BookingRowVm>();
            foreach (System.Data.DataRow r in dt.Rows)
            {
                rows.Add(new BookingRowVm
                {
                    BookingId = r.Field<int>("BookingId"),
                    BookingDate = r.Field<DateTime>("BookingDate"),
                    StartTime = r.Field<TimeSpan>("StartTime"),
                    EndTime = r.Field<TimeSpan>("EndTime"),
                    CourtName = Convert.ToString(r["CourtName"]),
                    BookedBy = Convert.ToString(r["FullName"]),
                    Status = Convert.ToString(r["Status"]),
                    Amount = dt.Columns.Contains("TotalAmount")
                                    ? Convert.ToDecimal(r["TotalAmount"])
                                    : 0m,
                    HasSlip = Convert.ToInt32(r["HasSlip"]) == 1,
                    SlipUrl = Url.Action("Slip", "Booking", new { id = r.Field<int>("BookingId") })
                });
            }

            // 2) group by วัน (เรียงล่าสุดก่อน)
            var groups = rows
                .OrderByDescending(x => x.BookingDate.Date)
                .GroupBy(x => x.BookingDate.Date)
                .Select(g => new BookingDayGroupVm
                {
                    Date = g.Key,
                    Items = g.ToList()
                })
                .ToList();

            // 3) view model สำหรับหน้า History แบบแบ่งกลุ่ม
            var vm = new BookingHistoryGroupedVm
            {
                Groups = groups,
                From = from?.ToString("yyyy-MM-dd"),
                To = to?.ToString("yyyy-MM-dd"),
                Status = status,
                FullName = FullName,
                Court = court,
                CourtId = courtId,
                IsAdmin = admin,
                CurrentUserId = uid
            };

          

            // --- ใส่หลังจากประกอบ vm เรียบร้อย ก่อน return View ---
            var pol = SportsBook.Data.Db.Query(
                "SELECT TOP 1 IsEnabled, HoursBeforeStart FROM CancellationPolicy");
            bool policyEnabled = false; int policyHours = 0;
            if (pol.Rows.Count > 0)
            {
                policyEnabled = Convert.ToBoolean(pol.Rows[0]["IsEnabled"]);
                policyHours = Convert.ToInt32(pol.Rows[0]["HoursBeforeStart"]);
            }
            ViewBag.CancelPolicyEnabled = policyEnabled;
            ViewBag.CancelPolicyHours = policyHours;
            ViewBag.ServerNow = DateTime.Now;   // ใช้ใน view

  return View("History", vm);

        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Cancel(int id)
        {
            int? uid = GetUserId(); if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid.Value);

            // โหลด booking
            var dt = Db.Query(@"SELECT BookingId, UserId, BookingDate, StartTime, EndTime, Status
                        FROM Bookings WHERE BookingId=@id",
                new SqlParameter("@id", id));
            if (dt.Rows.Count == 0) { TempData["Error"] = "ไม่พบรายการ"; return RedirectToAction("History"); }

            var r = dt.Rows[0];
            int userId = Convert.ToInt32(r["UserId"]);
            if (!admin && userId != uid.Value) { TempData["Error"] = "ไม่มีสิทธิยกเลิกรายการนี้"; return RedirectToAction("History"); }

            string status = Convert.ToString(r["Status"]);
            if (status != "รอชำระ") { TempData["Error"] = "ยกเลิกได้เฉพาะรายการที่รอชำระ"; return RedirectToAction("History"); }

            // นโยบายยกเลิก (ถ้าไม่ใช่ admin ให้บังคับใช้)
            var pol = Db.Query("SELECT TOP 1 IsEnabled, HoursBeforeStart FROM CancellationPolicy");
            bool enabled = false; int hours = 0;
            if (pol.Rows.Count > 0) { enabled = Convert.ToBoolean(pol.Rows[0]["IsEnabled"]); hours = Convert.ToInt32(pol.Rows[0]["HoursBeforeStart"]); }

            if (!admin && enabled)
            {
                var date = (DateTime)r["BookingDate"];
                var st = (TimeSpan)r["StartTime"];
                var startAt = date.Date + st;
                if ((startAt - DateTime.Now).TotalHours < hours)
                {
                    TempData["Error"] = $"ยกเลิกได้ต้องล่วงหน้าอย่างน้อย {hours} ชั่วโมง";
                    return RedirectToAction("History");
                }
            }

            Db.Execute(@"UPDATE Bookings SET Status=N'ยกเลิก' WHERE BookingId=@id",
                new SqlParameter("@id", id));

            TempData["ok"] = "ยกเลิกการจองเรียบร้อยแล้ว";
            return RedirectToAction("History");
        }

        [HttpGet]
        public ActionResult Slip(int id)
        {
            int? uid = GetUserId(); if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid ?? 0);

            // ตรวจสิทธิ์เจ้าของ/แอดมิน
            var own = Db.Query("SELECT UserId FROM Bookings WHERE BookingId=@id",
                new SqlParameter("@id", id));
            if (own.Rows.Count == 0) return HttpNotFound();
            if (!admin && Convert.ToInt32(own.Rows[0]["UserId"]) != uid.Value)
                return new HttpUnauthorizedResult();

            var row = Db.Query("SELECT Slip, SlipContent FROM Bookings WHERE BookingId=@id",
                new SqlParameter("@id", id));
            if (row.Rows.Count == 0) return HttpNotFound();

            var dr = row.Rows[0];

            byte[] bytes = null;
            if (dr["Slip"] != DBNull.Value) bytes = (byte[])dr["Slip"];
            else if (dr["SlipContent"] != DBNull.Value)
            {
                // รองรับทั้ง base64 (string) และ varbinary ที่เผลอเก็บลงฟิลด์นี้
                if (dr["SlipContent"] is string s) bytes = Convert.FromBase64String(s);
                else bytes = (byte[])dr["SlipContent"];
            }
            if (bytes == null || bytes.Length == 0) return HttpNotFound();

            // เดา content-type แบบง่ายจาก signature
            string mime = "application/octet-stream";
            if (bytes.Length > 4)
            {
                // PNG
                if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) mime = "image/png";
                // JPEG
                else if (bytes[0] == 0xFF && bytes[1] == 0xD8) mime = "image/jpeg";
                // PDF
                else if (bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46) mime = "application/pdf";
            }
            return File(bytes, mime);
        }


        [HttpGet]
        public ActionResult UploadSlip(int id)
        {
            int? uid = GetUserId(); if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid.Value);

            var dt = Db.Query(@"SELECT BookingId, UserId, Status, TotalAmount
                        FROM Bookings WHERE BookingId=@id",
                new SqlParameter("@id", id));
            if (dt.Rows.Count == 0) return RedirectToAction("History");

            var r = dt.Rows[0];
            int userId = Convert.ToInt32(r["UserId"]);
            if (!admin && userId != uid.Value) return RedirectToAction("History");

            ViewBag.BookingId = id;
            ViewBag.Status = Convert.ToString(r["Status"]);
            ViewBag.Amount = r["TotalAmount"] == DBNull.Value ? 0m : Convert.ToDecimal(r["TotalAmount"]);
            return View("~/Views/Booking/UploadSlip.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult UploadSlip(int id, HttpPostedFileBase file)
        {
            int? uid = GetUserId(); if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid.Value);

            var dt = Db.Query(@"SELECT BookingId, UserId, Status FROM Bookings WHERE BookingId=@id",
                new SqlParameter("@id", id));
            if (dt.Rows.Count == 0) { TempData["Error"] = "ไม่พบรายการ"; return RedirectToAction("History"); }

            var r = dt.Rows[0];
            int userId = Convert.ToInt32(r["UserId"]);
            if (!admin && userId != uid.Value) { TempData["Error"] = "ไม่มีสิทธิ"; return RedirectToAction("History"); }

            if (file == null || file.ContentLength == 0)
            {
                TempData["Error"] = "กรุณาเลือกไฟล์สลิป";
                return RedirectToAction("UploadSlip", new { id });
            }

            byte[] bytes;
            using (var ms = new MemoryStream())
            {
                file.InputStream.CopyTo(ms);
                bytes = ms.ToArray();
            }

            // เก็บลง Slip (varbinary) — ถ้าคุณใช้ SlipContent เป็น base64 ก็ปรับตามนั้น
            Db.Execute(@"UPDATE Bookings SET Slip=@b WHERE BookingId=@id",
                new SqlParameter("@b", bytes),
                new SqlParameter("@id", id));

            TempData["ok"] = "อัปโหลดสลิปเรียบร้อย";
            return RedirectToAction("History");
        }





        [HttpGet]
        public ActionResult HistoryExcel(DateTime? from, DateTime? to, string status, string FullName, string court, int? courtId)
        {
            int? uid = GetUserId();
            if (uid == null) return RedirectToAction("Login", "Account");

            bool admin = IsAdmin(uid.Value);

            var dt = GetHistoryData(uid.Value, admin, from, to, status, FullName, court, courtId);

            // แปลง DataTable → Excel (ใช้ NPOI หรือ ClosedXML)
            using (var wb = new ClosedXML.Excel.XLWorkbook())
            {
                var ws = wb.Worksheets.Add("Bookings");
                ws.Cell(1, 1).InsertTable(dt);  // ดึงชื่อคอลัมน์จาก DataTable อัตโนมัติ

                using (var ms = new System.IO.MemoryStream())
                {
                    wb.SaveAs(ms);
                    ms.Seek(0, System.IO.SeekOrigin.Begin);
                    return File(ms.ToArray(),
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        "BookingHistory.xlsx");
                }
            }
        }


 
[HttpGet]
    public ActionResult HistoryCsv(DateTime? from, DateTime? to, string status, string FullName, string court, int? courtId)
    {
        int? uid = GetUserId();
        if (uid == null) return RedirectToAction("Login", "Account");
        bool admin = IsAdmin(uid.Value);

        // ดึงข้อมูลเดียวกับหน้า History
        var dt = GetHistoryData(uid.Value, admin, from, to, status, FullName, court, courtId);

        // ===== CSV =====
        string CsvEscape(object o)
        {
            var s = o == null ? "" : o.ToString();
            // escape " และคอมมา
            s = s.Replace("\"", "\"\"");
            return $"\"{s}\"";
        }

        var sb = new StringBuilder();

        // header
        sb.AppendLine(string.Join(",",
            CsvEscape("BookingId"),
            CsvEscape("วันที่"),
            CsvEscape("เวลาเริ่ม"),
            CsvEscape("เวลาสิ้นสุด"),
            CsvEscape("สนาม"),
            CsvEscape("ผู้จอง"),
            CsvEscape("สถานะ"),
            CsvEscape("ยอดรวม")));

        // rows
        foreach (System.Data.DataRow r in dt.Rows)
        {
            sb.AppendLine(string.Join(",",
                CsvEscape(r["BookingId"]),
                CsvEscape(((DateTime)r["BookingDate"]).ToString("yyyy-MM-dd")),
                CsvEscape(TimeSpan.Parse(r["StartTime"].ToString()).ToString(@"hh\:mm")),
                CsvEscape(TimeSpan.Parse(r["EndTime"].ToString()).ToString(@"hh\:mm")),
                CsvEscape(r["CourtName"]),
                CsvEscape(r["FullName"]),
                CsvEscape(r["Status"]),
                CsvEscape(dt.Columns.Contains("TotalAmount") ? Convert.ToDecimal(r["TotalAmount"]).ToString("0.00") : "0.00")
            ));
        }

        // ใส่ BOM กันภาษาไทยเพี้ยนใน Excel
        var utf8Bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var bytes = utf8Bom.GetBytes(sb.ToString());

        var fileName = $"BookingHistory_{DateTime.Now:yyyyMMdd_HHmm}.csv";
        return File(bytes, "text/csv", fileName);
    }

        [HttpGet]
        public ActionResult HistoryPdf(DateTime? from, DateTime? to, string status, string FullName, string court, int? courtId)
        {
            int? uid = GetUserId();
            if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid.Value);

            var dt = GetHistoryData(uid.Value, admin, from, to, status, FullName, court, courtId);

            var rows = new List<BookingRowVm>();
            foreach (System.Data.DataRow r in dt.Rows)
            {
                rows.Add(new BookingRowVm
                {
                    BookingId = r.Field<int>("BookingId"),
                    BookingDate = r.Field<DateTime>("BookingDate"),
                    StartTime = r.Field<TimeSpan>("StartTime"),
                    EndTime = r.Field<TimeSpan>("EndTime"),
                    CourtName = Convert.ToString(r["CourtName"]),
                    BookedBy = Convert.ToString(r["FullName"]),
                    Status = Convert.ToString(r["Status"]),
                    Amount = dt.Columns.Contains("TotalAmount") ? Convert.ToDecimal(r["TotalAmount"]) : 0m,
                    HasSlip = Convert.ToInt32(r["HasSlip"]) == 1,
                    SlipUrl = Url.Action("Slip", "Booking", new { id = r.Field<int>("BookingId") })
                });           
            }

            var vm = new BookingHistoryVm
            {
                Rows = rows,
                From = from?.ToString("yyyy-MM-dd"),
                To = to?.ToString("yyyy-MM-dd"),
                Status = status,
                FullName = FullName,
                Court = court,
                CourtId = courtId,
                IsAdmin = admin,
                CurrentUserId = uid
            };

            return new Rotativa.ViewAsPdf("HistoryPdf", vm)
            {
                FileName = $"BookingHistory_{DateTime.Now:yyyyMMdd_HHmm}.pdf",
                PageSize = Rotativa.Options.Size.A4,
                PageOrientation = Rotativa.Options.Orientation.Landscape
            };
        }


        [HttpGet]
        public ActionResult Details(int id)
        {
            int? uid = GetUserId();
            if (uid == null) return RedirectToAction("Login", "Account");
            bool admin = IsAdmin(uid.Value);

            var sql = @"
        SELECT  b.BookingId, b.UserId, u.FullName, u.Phone, u.Email,
                b.CourtId, c.CourtName, b.BookingDate, b.StartTime, b.EndTime,
                b.Status, b.TotalAmount, b.PaymentMethod,
                b.Slip, b.SlipContent, b.CreatedAt, b.PaidAt
        FROM Bookings b
        INNER JOIN Courts c ON c.CourtId = b.CourtId
        INNER JOIN Users  u ON u.UserId  = b.UserId
        WHERE b.BookingId = @id";
            var dt = Db.Query(sql, new SqlParameter("@id", id));
            if (dt.Rows.Count == 0) return HttpNotFound();

            var r = dt.Rows[0];

            var vm = new BookingDetailVm
            {
                BookingId = (int)r["BookingId"],
                UserId = (int)r["UserId"],
                FullName = Convert.ToString(r["FullName"]),
                Phone = Convert.ToString(r["Phone"]),
                Email = Convert.ToString(r["Email"]),
                CourtId = (int)r["CourtId"],
                CourtName = Convert.ToString(r["CourtName"]),
                BookingDate = (DateTime)r["BookingDate"],
                StartTime = (TimeSpan)r["StartTime"],
                EndTime = (TimeSpan)r["EndTime"],
                Status = Convert.ToString(r["Status"]),
                TotalAmount = r["TotalAmount"] == DBNull.Value ? 0m : Convert.ToDecimal(r["TotalAmount"]),
                PaymentMethod = Convert.ToString(r["PaymentMethod"]),
                HasSlip = !(r["Slip"] is DBNull) || !(r["SlipContent"] is DBNull),
                CreatedAt = r["CreatedAt"] == DBNull.Value ? (DateTime?)null : (DateTime)r["CreatedAt"],
                PaidAt = r["PaidAt"] == DBNull.Value ? (DateTime?)null : (DateTime)r["PaidAt"]
            };

            // อนุญาตเฉพาะเจ้าของหรือ Admin
            if (!admin && vm.UserId != uid.Value)
                return RedirectToAction("History");

            return View("~/Views/Booking/Details.cshtml", vm);
        }



    }
}
