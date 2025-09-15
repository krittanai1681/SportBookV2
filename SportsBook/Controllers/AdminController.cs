using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Web.Mvc;
using SportsBook.Data;
using SportsBook.Services;
using SportsBook.Models;
using SportsBook.Utils;

namespace SportsBook.Controllers
{
    //[AdminOnly]
    public class AdminController : Controller
    {
        private byte[] Sha256(string s)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
        }

        private bool IsAdmin()
        {
            var c = Request.Cookies["TBAuth"]; return c != null && c["role"] == "Admin";
        }

        public ActionResult Dashboard()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var today = Db.Scalar("SELECT COUNT(1) FROM Bookings WHERE CAST(BookingDate as date)=CAST(GETDATE() as date)") ?? 0;
            var month = Db.Scalar("SELECT COUNT(1) FROM Bookings WHERE YEAR(BookingDate)=YEAR(GETDATE()) AND MONTH(BookingDate)=MONTH(GETDATE())") ?? 0;
            var year = Db.Scalar("SELECT COUNT(1) FROM Bookings WHERE YEAR(BookingDate)=YEAR(GETDATE())") ?? 0;
            var revenue = Db.Scalar("SELECT ISNULL(SUM(TotalAmount),0) FROM Bookings WHERE Status=N'ชำระแล้ว'") ?? 0m;
            ViewBag.Today = today; ViewBag.Month = month; ViewBag.Year = year; ViewBag.Revenue = revenue;
            return View();
        }


        // ===== Users =====
        //[HttpGet]
        //public ActionResult Users(string q = "", string status = "", string role = "")
        //{
        //    if (!IsAdmin()) return RedirectToAction("Login", "Account");
        //    var sql = @"IF OBJECT_ID('dbo.Users') IS NULL
        //                SELECT TOP 0 0 AS UserId, N'' AS FullName, N'' AS Email, N'' AS Phone, N'' AS LineId, N'User' AS Role, N'ปกติ' AS Status, 0 AS IsDeleted
        //               ELSE
        //                SELECT UserId, FullName, Email, Phone, LineId, Role, Status, IsDeleted
        //                FROM Users
        //                WHERE IsDeleted = 0";
        //    var prms = new List<SqlParameter>();
        //    if (!string.IsNullOrWhiteSpace(q)) { sql += " AND (FullName LIKE @q OR Email LIKE @q OR Phone LIKE @q OR LineId LIKE @q)"; prms.Add(new SqlParameter("@q", "%" + q.Trim() + "%")); }
        //    if (!string.IsNullOrWhiteSpace(status)) { sql += " AND Status = @s"; prms.Add(new SqlParameter("@s", status)); }
        //    if (!string.IsNullOrWhiteSpace(role)) { sql += " AND Role = @r"; prms.Add(new SqlParameter("@r", role)); }
        //    sql += " ORDER BY UserId DESC";
        //    DataTable dt;
        //    try { dt = Db.Query(sql, prms.ToArray()); }
        //    catch
        //    {
        //        dt = new DataTable();
        //        dt.Columns.Add("UserId", typeof(int));
        //        dt.Columns.Add("FullName", typeof(string));
        //        dt.Columns.Add("Email", typeof(string));
        //        dt.Columns.Add("Phone", typeof(string));
        //        dt.Columns.Add("LineId", typeof(string));
        //        dt.Columns.Add("Role", typeof(string));
        //        dt.Columns.Add("Status", typeof(string));
        //    }
        //    ViewBag.Q = q; ViewBag.Status = status; ViewBag.Role = role;
        //    return View("~/Views/Admin/Users/Index.cshtml", dt);
        //}

        // ============== USERS ==============

        [HttpGet]
        public ActionResult Users(string q = "", string status = "", string role = "")
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var sql = @"IF OBJECT_ID('dbo.Users') IS NULL
                        SELECT TOP 0 0 AS UserId, N'' AS FullName, N'' AS Email, N'' AS Phone, N'' AS LineId, N'User' AS Role, N'ปกติ' AS Status, 0 AS IsDeleted
                       ELSE
                        SELECT UserId, FullName, Email, Phone, LineId, Role, Status, IsDeleted
                        FROM Users
                        WHERE IsDeleted = 0";
            var ps = new List<SqlParameter>();
            if (!string.IsNullOrWhiteSpace(q))
            {
                sql += " AND (FullName LIKE @q OR Email LIKE @q OR Phone LIKE @q OR LineId LIKE @q)";
                ps.Add(new SqlParameter("@q", "%" + q.Trim() + "%"));
            }
            if (!string.IsNullOrWhiteSpace(status)) { sql += " AND Status=@s"; ps.Add(new SqlParameter("@s", status)); }
            if (!string.IsNullOrWhiteSpace(role)) { sql += " AND Role=@r"; ps.Add(new SqlParameter("@r", role)); }
            sql += " ORDER BY UserId DESC";

            DataTable dt;
            try { dt = Db.Query(sql, ps.ToArray()); }
            catch
            {
                dt = new DataTable();
                dt.Columns.Add("UserId", typeof(int));
                dt.Columns.Add("FullName", typeof(string));
                dt.Columns.Add("Email", typeof(string));
                dt.Columns.Add("Phone", typeof(string));
                dt.Columns.Add("LineId", typeof(string));
                dt.Columns.Add("Role", typeof(string));
                dt.Columns.Add("Status", typeof(string));
            }
            ViewBag.Q = q; ViewBag.Status = status; ViewBag.Role = role;
            return View("~/Views/Admin/Users/Index.cshtml", dt);
        }

        [HttpGet]
        public ActionResult AddUser()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            return View("~/Views/Admin/Users/AddUser.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult AddUser(string FullName, string Email, string Phone, string LineId, string Role = "User", string Status = "ปกติ", string Password = null, string ConfirmPassword = null)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");


            // duplicate?
            var dup = Db.Scalar("SELECT 1 FROM Users WHERE Email=@e AND IsDeleted=0",
                new SqlParameter("@e", Email));
            if (dup != null)
            {
                ViewBag.Error = "อีเมลนี้ถูกใช้สมัครแล้ว";
                return View();
            }

            if (string.IsNullOrWhiteSpace(Role)) Role = "User";
            if (string.IsNullOrWhiteSpace(Status)) Status = "ปกติ";


            var hash = Sha256(Password);

            Db.Execute(@"INSERT INTO Users(FullName,Email,Phone,LineId,PasswordHash,Role,Status,IsDeleted)
                         VALUES(@n,@e,@p,@l,@pwd,@r,@s,0)",
                new SqlParameter("@n", (object)(FullName ?? "") ?? DBNull.Value),
                new SqlParameter("@e", (object)(Email ?? "") ?? DBNull.Value),
                new SqlParameter("@p", (object)(Phone ?? "") ?? DBNull.Value),
                new SqlParameter("@l", (object)(LineId ?? "") ?? DBNull.Value),
                new SqlParameter("@pwd", hash),
                new SqlParameter("@r", Role),
                new SqlParameter("@s", Status));

            SportsBook.Services.Notifier.AddUser(FullName, Email, Role);
            return RedirectToAction("Users");
        }

        [HttpGet]
        public ActionResult EditUser(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var dt = Db.Query("SELECT UserId, FullName, Email, Phone, LineId, Role, Status FROM Users WHERE UserId=@id",
                    new SqlParameter("@id", id));
                if (dt.Rows.Count == 0) return RedirectToAction("Users");
                return View("~/Views/Admin/Users/EditUser.cshtml", dt.Rows[0]);
            }
            catch
            {
                return RedirectToAction("Users");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult EditUser(int UserId, string FullName, string Email, string Phone, string LineId, string Role = "User", string Status = "ปกติ", string NewPassword = null)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            if (!string.IsNullOrEmpty(NewPassword))
            {
                var hash = Sha256(NewPassword);

                Db.Execute(@"UPDATE Users SET FullName=@n, Email=@e, Phone=@p, LineId=@l, Role=@r, Status=@s, PasswordHash=@pwd WHERE UserId=@id",
                    new SqlParameter("@n", (object)(FullName ?? "") ?? DBNull.Value),
                    new SqlParameter("@e", (object)(Email ?? "") ?? DBNull.Value),
                    new SqlParameter("@p", (object)(Phone ?? "") ?? DBNull.Value),
                    new SqlParameter("@l", (object)(LineId ?? "") ?? DBNull.Value),
                    new SqlParameter("@r", Role ?? "User"),
                    new SqlParameter("@s", Status ?? "ปกติ"),
                    new SqlParameter("@pwd", hash),
                    new SqlParameter("@id", UserId));
            }
            else
            {
                Db.Execute(@"UPDATE Users SET FullName=@n, Email=@e, Phone=@p, LineId=@l, Role=@r, Status=@s WHERE UserId=@id",
                    new SqlParameter("@n", (object)(FullName ?? "") ?? DBNull.Value),
                    new SqlParameter("@e", (object)(Email ?? "") ?? DBNull.Value),
                    new SqlParameter("@p", (object)(Phone ?? "") ?? DBNull.Value),
                    new SqlParameter("@l", (object)(LineId ?? "") ?? DBNull.Value),
                    new SqlParameter("@r", Role ?? "User"),
                    new SqlParameter("@s", Status ?? "ปกติ"),
                    new SqlParameter("@id", UserId));
            }
            return RedirectToAction("Users");
        }

        [HttpPost]
        public ActionResult ToggleBlock(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var cur = Db.Scalar("SELECT Status FROM Users WHERE UserId=@id", new SqlParameter("@id", id)) as string;
                var next = (cur != null && cur == "บล็อก") ? "ปกติ" : "บล็อก";
                Db.Execute("UPDATE Users SET Status=@s WHERE UserId=@id",
                    new SqlParameter("@s", next), new SqlParameter("@id", id));
            }
            catch { }
            return RedirectToAction("Users");
        }

        [HttpPost]
        public ActionResult DeleteUser(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try { Db.Execute("UPDATE Users SET IsDeleted=1 WHERE UserId=@id", new SqlParameter("@id", id)); } catch { }
            return RedirectToAction("Users");
        }

        // ===== Courts (list) =====
        public ActionResult Courts()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var dt = Db.Query("SELECT * FROM Courts WHERE IsDeleted=0 ORDER BY CourtName");
            return View("~/Views/Admin/Courts/Index.cshtml", dt);
        }

        [HttpGet]
        public ActionResult EditCourt(int? id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            if (id == null) return View("~/Views/Admin/Courts/Edit.cshtml");
            var dt = Db.Query("SELECT * FROM Courts WHERE CourtId=@id", new SqlParameter("@id", id));
            return View("~/Views/Admin/Courts/Edit.cshtml", dt.Rows.Count > 0 ? dt.Rows[0] : null);
        }

        [HttpPost]
        public ActionResult EditCourt(int? CourtId, string CourtName, string OpenTime, string CloseTime)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            if (CourtId == null)
            {
                Db.Execute("INSERT INTO Courts(CourtName,OpenTime,CloseTime,IsDeleted) VALUES(@n,@o,@c,0)",
                    new SqlParameter("@n", CourtName),
                    new SqlParameter("@o", TimeSpan.Parse(OpenTime)),
                    new SqlParameter("@c", TimeSpan.Parse(CloseTime)));
            }
            else
            {
                Db.Execute("UPDATE Courts SET CourtName=@n,OpenTime=@o,CloseTime=@c WHERE CourtId=@id",
                    new SqlParameter("@n", CourtName),
                    new SqlParameter("@o", TimeSpan.Parse(OpenTime)),
                    new SqlParameter("@c", TimeSpan.Parse(CloseTime)),
                    new SqlParameter("@id", CourtId));
            }
            return RedirectToAction("Courts");
        }

        [HttpPost]
        public ActionResult ToggleCourtClosed(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            Db.Execute("UPDATE Courts SET IsClosed = 1 - IsClosed WHERE CourtId=@id",
            new System.Data.SqlClient.SqlParameter("@id", id));
            return RedirectToAction("Courts");
        }

        [HttpPost]
        public ActionResult DeleteCourt(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            Db.Execute("UPDATE Courts SET IsDeleted=1 WHERE CourtId=@id", new SqlParameter("@id", id));
            return RedirectToAction("Courts");
        }

        public ActionResult Pricing(int courtId)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var courtName = Convert.ToString(Db.Scalar("SELECT CourtName FROM Courts WHERE CourtId=@id",
                new System.Data.SqlClient.SqlParameter("@id", courtId)) ?? "");

            var dt = Db.Query(@"SELECT PricingId, StartTime, EndTime, PricePerHour
                        FROM CourtPricing WHERE CourtId=@id AND IsDeleted=0
                        ORDER BY StartTime",
                new System.Data.SqlClient.SqlParameter("@id", courtId));

            var items = new List<PricingRowVm>();
            foreach (System.Data.DataRow r in dt.Rows)
            {
                items.Add(new PricingRowVm
                {
                    PricingId = r.Field<int>("PricingId"),
                    StartTime = r.Field<TimeSpan>("StartTime"),
                    EndTime = r.Field<TimeSpan>("EndTime"),
                    PricePerHour = Convert.ToDecimal(r["PricePerHour"])
                });
            }

            var vm = new CourtPricingVm
            {
                CourtId = courtId,
                CourtName = courtName,
                Items = items
            };
            return View("~/Views/Admin/Courts/Pricing.cshtml", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Pricing(CourtPricingVm form)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            if (form == null) return RedirectToAction("Pricing", new { courtId = 0 });

            if (form.StartTime >= form.EndTime)
            {
                TempData["err"] = "เวลาเริ่มต้องน้อยกว่าเวลาสิ้นสุด (ไม่รองรับข้ามเที่ยงคืนในฟอร์มนี้)";
                return RedirectToAction("Pricing", new { courtId = form.CourtId });
            }

            Db.Execute(@"INSERT INTO CourtPricing(CourtId, StartTime, EndTime, PricePerHour, IsDeleted)
                 VALUES(@c, @st, @en, @p, 0)",
                new System.Data.SqlClient.SqlParameter("@c", form.CourtId),
                new System.Data.SqlClient.SqlParameter("@st", form.StartTime),
                new System.Data.SqlClient.SqlParameter("@en", form.EndTime),
                new System.Data.SqlClient.SqlParameter("@p", form.PricePerHour)
            );

            TempData["ok"] = "เพิ่มช่วงราคาแล้ว";
            return RedirectToAction("Pricing", new { courtId = form.CourtId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DeletePricing(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            Db.Execute("UPDATE CourtPricing SET IsDeleted=1 WHERE PricingId=@id",
                new System.Data.SqlClient.SqlParameter("@id", id));
            TempData["ok"] = "ลบแล้ว";
            var courtId = (int)(Db.Scalar("SELECT CourtId FROM CourtPricing WHERE PricingId=@id",
                new System.Data.SqlClient.SqlParameter("@id", id)) ?? 0);
            return RedirectToAction("Pricing", new { courtId });
        }


        //หน้ากำหนดเงื่อนไขยกเลิกจอง
        [HttpGet]
        public ActionResult CancellationPolicy()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var dt = Db.Query(@"SELECT TOP 1 Id, IsEnabled, HoursBeforeStart, UpdatedAt
                            FROM CancellationPolicy ORDER BY Id");

            var vm = new CancellationPolicyVm();
            if (dt.Rows.Count > 0)
            {
                var r = dt.Rows[0];
                vm.Id = Convert.ToInt32(r["Id"]);
                vm.IsEnabled = Convert.ToBoolean(r["IsEnabled"]);
                vm.HoursBeforeStart = Convert.ToInt32(r["HoursBeforeStart"]);
                vm.UpdatedAt = r["UpdatedAt"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(r["UpdatedAt"]);
            }
            else
            {
                vm.IsEnabled = false;
                vm.HoursBeforeStart = 0;
                vm.UpdatedAt = null;
            }

            return View(@"~/Views/Admin/Settings/CancellationPolicy.cshtml", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult CancellationPolicy(CancellationPolicyVm form)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            if (form.HoursBeforeStart < 0)
                ModelState.AddModelError(nameof(form.HoursBeforeStart), "ต้องเป็นเลข 0 ขึ้นไป");

            if (!ModelState.IsValid)
                return View(@"~/Views/Admin/Settings/CancellationPolicy.cshtml", form);

            // upsert
            var exists = Db.Scalar("SELECT 1 FROM CancellationPolicy WHERE Id=@id",
                           new SqlParameter("@id", form.Id)) != null;

            if (exists)
            {
                Db.Execute(@"UPDATE CancellationPolicy 
                         SET IsEnabled=@e, HoursBeforeStart=@h, UpdatedAt=SYSUTCDATETIME()
                         WHERE Id=@id",
                    new SqlParameter("@e", form.IsEnabled),
                    new SqlParameter("@h", form.HoursBeforeStart),
                    new SqlParameter("@id", form.Id));
            }
            else
            {
                var newId = Db.Scalar(@"INSERT INTO CancellationPolicy(IsEnabled, HoursBeforeStart, UpdatedAt)
                                    VALUES(@e, @h, SYSUTCDATETIME());
                                    SELECT SCOPE_IDENTITY();",
                    new SqlParameter("@e", form.IsEnabled),
                    new SqlParameter("@h", form.HoursBeforeStart));
                form.Id = Convert.ToInt32(newId);
            }

            TempData["ok"] = "บันทึกนโยบายยกเลิกเรียบร้อยแล้ว";
            return RedirectToAction("CancellationPolicy");
        }
        //หน้ากำหนดเงื่อนไขยกเลิกจอง



        // ตารางรายการจอง
        // ตารางรายการจอง
        public ActionResult Bookings(string status, string dateFrom, string dateTo)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            DateTime tmp;
            DateTime? from = null, to = null;

            if (!string.IsNullOrEmpty(dateFrom) && DateTime.TryParse(dateFrom, out tmp))
                from = tmp.Date;
            if (!string.IsNullOrEmpty(dateTo) && DateTime.TryParse(dateTo, out tmp))
                to = tmp.Date;

            // ดีฟอลต์: 30 วันล่าสุด
            if (!from.HasValue && !to.HasValue)
            {
                to = DateTime.Today;
                from = to.Value.AddDays(-30);
            }

            var sql = @"
SELECT b.BookingId, u.FullName AS UserName, ISNULL(c.CourtName,'') AS Court,
       b.BookingDate, b.StartTime, b.EndTime,
       b.Status, b.TotalAmount,
       CASE WHEN b.Slip IS NOT NULL OR b.SlipContent IS NOT NULL THEN 1 ELSE 0 END AS HasSlip
FROM Bookings b
JOIN Users  u ON u.UserId  = b.UserId
JOIN Courts c ON c.CourtId = b.CourtId
WHERE 1=1";
            var ps = new List<SqlParameter>();

            if (from.HasValue) { sql += " AND CAST(b.BookingDate as date) >= @from"; ps.Add(new SqlParameter("@from", from.Value)); }
            if (to.HasValue) { sql += " AND CAST(b.BookingDate as date) <= @to"; ps.Add(new SqlParameter("@to", to.Value)); }
            if (!string.IsNullOrEmpty(status) && status != "ทั้งหมด")
            { sql += " AND b.Status=@status"; ps.Add(new SqlParameter("@status", status)); }

            sql += " ORDER BY b.BookingDate DESC, b.StartTime";

            var dt = Db.Query(sql, ps.ToArray());

            ViewBag.FilterFrom = from.HasValue ? from.Value.ToString("yyyy-MM-dd") : "";
            ViewBag.FilterTo = to.HasValue ? to.Value.ToString("yyyy-MM-dd") : "";
            ViewBag.FilterStatus = string.IsNullOrEmpty(status) ? "ทั้งหมด" : status;

            return View("~/Views/Admin/Bookings/Index.cshtml", dt);
        }



        [HttpPost]
        public ActionResult UpdateBooking(int id, string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            Db.Execute("UPDATE Bookings SET Status=@s, UpdatedAt=GETUTCDATE() WHERE BookingId=@id",
                new SqlParameter("@s", string.IsNullOrEmpty(status) ? "ชำระแล้ว" : status),
                new SqlParameter("@id", id));
            TempData["ok"] = "อัปเดตสถานะแล้ว";
            return RedirectToAction("Bookings");
        }


        // อัปโหลด/แทนที่สลิป
        // อัปโหลด/แทนที่สลิป
        [HttpPost]
        public ActionResult UploadSlip(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var f = Request.Files["slip"];
            if (f == null || f.ContentLength == 0)
            {
                TempData["err"] = "กรุณาเลือกไฟล์สลิป";
                return RedirectToAction("Bookings");
            }

            // จำกัดชนิด/ขนาดไฟล์
            var allowed = new[] { "image/jpeg", "image/jpg", "image/png", "image/pjpeg" };
            var ct = (f.ContentType ?? "").ToLowerInvariant();
            if (Array.IndexOf(allowed, ct) < 0)
            {
                TempData["err"] = "รองรับเฉพาะไฟล์รูปภาพ PNG/JPG";
                return RedirectToAction("Bookings");
            }
            if (f.ContentLength > 6 * 1024 * 1024) // 6MB
            {
                TempData["err"] = "ไฟล์ใหญ่เกิน 6MB";
                return RedirectToAction("Bookings");
            }

            var expectedRow = Db.Query("SELECT TotalAmount FROM Bookings WHERE BookingId=@id",
                                       new SqlParameter("@id", id));
            if (expectedRow.Rows.Count == 0)
            {
                TempData["err"] = "ไม่พบรายการจอง";
                return RedirectToAction("Bookings");
            }
            var expected = Convert.ToDecimal(expectedRow.Rows[0]["TotalAmount"]);

            using (var ms = new MemoryStream())
            {
                f.InputStream.CopyTo(ms);
                ms.Position = 0;

                // แอดมิน: อนุญาตลิงก์ธนาคาร/ข้อความอ้างอิง เพื่อรับสลิปจากทุกธนาคารได้จริง
                var vr = SportsBook.Services.SlipVerifier.Verify(
                    ms, id, expected,
                    allowBankSlipUrl: true,
                    requireAmountMatch: true,
                    allowAnyHttpsBankSlipUrl: true,
                    allowAnyDecodedTextSlip: true
                );

                if (!vr.Ok)
                {
                    TempData["err"] = "สลิปไม่ผ่านการตรวจ: " + vr.Error;
                    return RedirectToAction("Bookings");
                }

                // เตรียมข้อมูลบันทึก
                ms.Position = 0;
                byte[] bin = ms.ToArray();
                string fileName = f.FileName ?? ("slip_" + id);
                string contentType = string.IsNullOrWhiteSpace(f.ContentType) ? "image/jpeg" : f.ContentType;
                string payload = vr.Info?.RawPayload;              // NVARCHAR(MAX)
                byte[] hash = vr.QrHash;                           // VARBINARY(32)
                string slipType = vr.SlipType ?? (vr.Info?.IsPromptPay == true ? "EMV" : "BANK_URL");

                // พารามิเตอร์แบบระบุชนิดชัดเจน (กัน type mismatch)
                var pHash = new SqlParameter("@h", (object)hash ?? DBNull.Value) { SqlDbType = SqlDbType.VarBinary };
                var pPayload = new SqlParameter("@pl", (object)payload ?? DBNull.Value) { SqlDbType = SqlDbType.NVarChar };

                Db.Execute(@"
            UPDATE Bookings
               SET Slip=@b,                   -- เก็บลงทั้งสองคอลัมน์
                   SlipContent=@b,
                   SlipContentType=@ct,
                   SlipFileName=@fn,
                   SlipQrPayload=@pl,         -- NVARCHAR(MAX)
                   SlipQrHash=@h,             -- VARBINARY(32)
                   SlipType=@t,
                   UpdatedAt=GETUTCDATE()
             WHERE BookingId=@id",
                    new SqlParameter("@b", bin),
                    new SqlParameter("@ct", contentType),
                    new SqlParameter("@fn", fileName),
                    pPayload,
                    pHash,
                    new SqlParameter("@t", (object)slipType ?? DBNull.Value),
                    new SqlParameter("@id", id)
                );

                TempData["ok"] = $"อัปโหลดสลิปแล้ว ({slipType})";
                SportsBook.Services.Notifier.Payment(id, "Admin", $"อัปโหลดสลิป ({slipType})");
            }

            return RedirectToAction("Bookings");
        }



        // ดู/ดาวน์โหลด/ลบสลิป
        public FileResult Slip(int id)
        {
            if (!IsAdmin()) return null;
            var dt = Db.Query("SELECT Slip FROM Bookings WHERE BookingId=@id", new SqlParameter("@id", id));
            if (dt.Rows.Count == 0 || dt.Rows[0]["Slip"] == DBNull.Value) return null;
            var b = (byte[])dt.Rows[0]["Slip"];
            string mime = (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8) ? "image/jpeg"
                        : (b.Length > 3 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) ? "image/png"
                        : "application/octet-stream";
            return File(b, mime);
        }

        public FileResult DownloadSlip(int id)
        {
            if (!IsAdmin()) return null;
            var dt = Db.Query("SELECT Slip FROM Bookings WHERE BookingId=@id", new SqlParameter("@id", id));
            if (dt.Rows.Count == 0 || dt.Rows[0]["Slip"] == DBNull.Value) return null;
            var b = (byte[])dt.Rows[0]["Slip"];
            string mime = (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8) ? "image/jpeg"
                        : (b.Length > 3 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) ? "image/png"
                        : "application/octet-stream";
            return File(b, mime, "Slip_" + id + ".png");
        }

        [HttpPost]
        public ActionResult RemoveSlip(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            Db.Execute(@"
        UPDATE Bookings SET
            Slip = NULL,
            SlipContent = NULL,
            SlipContentType = NULL,
            SlipFileName = NULL,
            SlipQrPayload = NULL,
            SlipQrHash = NULL,
            SlipType = NULL,
            -- ถ้าต้องการให้กลับไปสถานะรอชำระด้วย ให้ปลดคอมเมนต์บรรทัดถัดไป
            -- Status = CASE WHEN Status = N'ชำระแล้ว' THEN N'รอชำระ' ELSE Status END,
            PaidAt = NULL,
            UpdatedAt = GETUTCDATE()
        WHERE BookingId = @id",
                new SqlParameter("@id", id));

            TempData["ok"] = "ลบสลิปแล้ว";
            return RedirectToAction("Bookings");
        }



        // + เพิ่มการจอง (ฟอร์ม)
        [HttpGet]
        public ActionResult NewBooking()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            ViewBag.Users = Db.Query("SELECT UserId, FullName FROM Users WHERE IsDeleted=0 ORDER BY FullName");
            ViewBag.Courts = Db.Query("SELECT CourtId, CourtName FROM Courts WHERE IsDeleted=0 ORDER BY CourtName");
            ViewBag.Today = DateTime.Today;
            return View("~/Views/Admin/Bookings/New.cshtml");
        }

        // + เพิ่มการจอง (บันทึก)
        [HttpPost]
        public ActionResult NewBooking(int UserId, int CourtId, DateTime BookingDate, string StartTime, string EndTime, string Status, decimal? TotalAmount, string courtName, string adminName)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            TimeSpan st = TimeSpan.Parse(StartTime);
            TimeSpan en = TimeSpan.Parse(EndTime);
            if (en <= st) { TempData["err"] = "เวลาสิ้นสุดต้องมากกว่าเวลาเริ่ม"; return RedirectToAction("NewBooking"); }

            // กันทับซ้อน
            var cntObj = Db.Scalar(@"
                SELECT COUNT(1) FROM Bookings
                WHERE CourtId=@c AND CAST(BookingDate as date)=@d AND Status<>'ยกเลิก'
                  AND ((@st < EndTime) AND (@en > StartTime))",
                new SqlParameter("@c", CourtId),
                new SqlParameter("@d", BookingDate.Date),
                new SqlParameter("@st", st),
                new SqlParameter("@en", en));
            int cnt = cntObj == null ? 0 : Convert.ToInt32(cntObj);
            if (cnt > 0) { TempData["err"] = "ช่วงเวลาทับซ้อนกับการจองอื่น"; return RedirectToAction("NewBooking"); }

            // คำนวณอัตโนมัติถ้าไม่ได้ใส่
            if (!TotalAmount.HasValue || TotalAmount.Value <= 0)
                TotalAmount = PricingService.CalculateAmount(CourtId, BookingDate, st, en);

            var d = DateHelper.ToGregorian(BookingDate.Date);

            string sql = @"
                INSERT INTO Bookings(UserId,CourtId,BookingDate,StartTime,EndTime,Status,TotalAmount,CreatedAt,UpdatedAt)
                VALUES(@u,@c,@d,@st,@en,@s,@amt,GETUTCDATE(),GETUTCDATE());
                           SELECT SCOPE_IDENTITY();";
            var idObj = Db.Scalar(sql,
         new SqlParameter("@u", UserId),
                new SqlParameter("@c", CourtId),
                new SqlParameter("@d", d),
                new SqlParameter("@st", st),
                new SqlParameter("@en", en),
                new SqlParameter("@s", string.IsNullOrEmpty(Status) ? "ชำระแล้ว" : Status),
                new SqlParameter("@amt", TotalAmount.Value));
            int bookingId = Convert.ToInt32(idObj);

            TempData["ok"] = "สร้างการจองแล้ว";
            SportsBook.Services.Notifier.Booking(bookingId, courtName, d, st, en, adminName, TotalAmount.Value);


            return RedirectToAction("Bookings");
        }

        // (มีอยู่แล้ว) แก้ไขข้อมูลการจอง GET/POST → ใช้ของเดิมได้

        [HttpGet]
        public ActionResult EditBooking(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var dt = Db.Query(@"
        SELECT b.*, u.FullName AS UserName, ISNULL(c.CourtName,'') AS CourtName
        FROM Bookings b
        JOIN Users u ON u.UserId=b.UserId
        JOIN Courts c ON c.CourtId=b.CourtId
        WHERE b.BookingId=@id",
                new SqlParameter("@id", id));
            if (dt.Rows.Count == 0) return HttpNotFound();
            ViewBag.Courts = Db.Query("SELECT CourtId,CourtName FROM Courts WHERE IsDeleted=0 ORDER BY CourtName");
            return View("~/Views/Admin/Bookings/Edit.cshtml", dt.Rows[0]);
        }

        [HttpPost]
        public ActionResult EditBooking(int BookingId, int CourtId, DateTime BookingDate, string StartTime, string EndTime, string Status, decimal? TotalAmount)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var st = TimeSpan.Parse(StartTime);
            var en = TimeSpan.Parse(EndTime);
            if (en <= st)
            {
                TempData["err"] = "ช่วงเวลาไม่ถูกต้อง";
                return RedirectToAction("EditBooking", new { id = BookingId });
            }

            string ov = @"SELECT COUNT(1) FROM Bookings
                  WHERE BookingId<>@id AND CourtId=@c AND CAST(BookingDate as date)=@d AND Status<>'ยกเลิก'
                    AND ((@st < EndTime) AND (@en > StartTime))";
            var cntObj = Db.Scalar(ov,
                new SqlParameter("@id", BookingId),
                new SqlParameter("@c", CourtId),
                new SqlParameter("@d", BookingDate.Date),
                new SqlParameter("@st", st),
                new SqlParameter("@en", en));
            int cnt = cntObj == null ? 0 : Convert.ToInt32(cntObj);
            if (cnt > 0)
            {
                TempData["err"] = "ช่วงเวลาซ้ำกับรายการอื่น";
                return RedirectToAction("EditBooking", new { id = BookingId });
            }

            if (!TotalAmount.HasValue || TotalAmount.Value <= 0)
                TotalAmount = PricingService.CalculateAmount(CourtId, BookingDate, st, en);

            Db.Execute(@"UPDATE Bookings
                                SET CourtId=@c, BookingDate=@d, StartTime=@st, EndTime=@en,
                                    Status=@s, TotalAmount=@amt, UpdatedAt=GETUTCDATE()
                                WHERE BookingId=@id",
                new SqlParameter("@c", CourtId),
                new SqlParameter("@d", BookingDate.Date),
                new SqlParameter("@st", st),
                new SqlParameter("@en", en),
                new SqlParameter("@s", Status ?? "ชำระแล้ว"),
                new SqlParameter("@amt", TotalAmount.Value),
                new SqlParameter("@id", BookingId));

            TempData["ok"] = "บันทึกแล้ว";
            return RedirectToAction("Bookings");
        }

        private string DetectImageMime(byte[] b)
        {
            if (b != null && b.Length >= 4)
            {
                if (b[0] == 0xFF && b[1] == 0xD8) return "image/jpeg";
                if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
                if (b[0] == 0x47 && b[1] == 0x49 && b[2] == 0x46) return "image/gif";
            }
            return "application/octet-stream";
        }


        //หน้า “ตั้งค่าระบบแจ้งเตือน” (เมนูใหม่ในแอดมิน)
        [HttpGet]
        public ActionResult NotifySettings()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var dt = Db.Query("SELECT TOP 1 * FROM NotificationSettings ORDER BY Id");
            if (dt.Rows.Count == 0) { Db.Execute("INSERT INTO NotificationSettings(IsEnabled) VALUES(0)"); dt = Db.Query("SELECT TOP 1 * FROM NotificationSettings ORDER BY Id"); }
            return View("~/Views/Admin/NotifySettings/Index.cshtml", dt.Rows[0]);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult NotifySettingsSave(FormCollection f)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            string sql = @"
 UPDATE NotificationSettings SET
   IsEnabled=@en,
   DefaultToken=@dtk, DefaultChatId=@dch,

   RegisterEnabled=@re, RegisterToken=@rtk, RegisterChatId=@rch,
   AddUserEnabled=@ae,   AddUserToken=@atk, AddUserChatId=@ach,
   PaymentEnabled=@pe,   PaymentToken=@ptk, PaymentChatId=@pch,
   BookingEnabled=@be,   BookingToken=@btk, BookingChatId=@bch,
   CancelEnabled=@ce,    CancelToken=@ctk,  CancelChatId=@cch,
   UpdatedAt=GETUTCDATE()
 WHERE Id=(SELECT TOP 1 Id FROM NotificationSettings ORDER BY Id);
";
            Db.Execute(sql,
                new SqlParameter("@en", f["IsEnabled"] == "on" ? 1 : 0),

                new SqlParameter("@dtk", (object)(f["DefaultToken"] ?? "").Trim()),
                new SqlParameter("@dch", (object)(f["DefaultChatId"] ?? "").Trim()),

                new SqlParameter("@re", f["RegisterEnabled"] == "on" ? 1 : 0),
                new SqlParameter("@rtk", (object)(f["RegisterToken"] ?? "").Trim()),
                new SqlParameter("@rch", (object)(f["RegisterChatId"] ?? "").Trim()),

                new SqlParameter("@ae", f["AddUserEnabled"] == "on" ? 1 : 0),
                new SqlParameter("@atk", (object)(f["AddUserToken"] ?? "").Trim()),
                new SqlParameter("@ach", (object)(f["AddUserChatId"] ?? "").Trim()),

                new SqlParameter("@pe", f["PaymentEnabled"] == "on" ? 1 : 0),
                new SqlParameter("@ptk", (object)(f["PaymentToken"] ?? "").Trim()),
                new SqlParameter("@pch", (object)(f["PaymentChatId"] ?? "").Trim()),

                new SqlParameter("@be", f["BookingEnabled"] == "on" ? 1 : 0),
                new SqlParameter("@btk", (object)(f["BookingToken"] ?? "").Trim()),
                new SqlParameter("@bch", (object)(f["BookingChatId"] ?? "").Trim()),

                new SqlParameter("@ce", f["CancelEnabled"] == "on" ? 1 : 0),
                new SqlParameter("@ctk", (object)(f["CancelToken"] ?? "").Trim()),
                new SqlParameter("@cch", (object)(f["CancelChatId"] ?? "").Trim())
            );

            TempData["ok"] = "บันทึกการตั้งค่าแล้ว";
            return RedirectToAction("NotifySettings");
        }




        // GET: ตั้งค่า PromptPay
        [HttpGet]
        public ActionResult PromptPay()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var dt = SportsBook.Data.Db.Query("SELECT TOP 1 * FROM PromptPaySettings ORDER BY Id");
            if (dt.Rows.Count == 0)
            {
                SportsBook.Data.Db.Execute("INSERT INTO PromptPaySettings(IsEnabled,AccountType,AccountId,UseDynamic,EmbedBookingId) VALUES(0,'MOBILE','0066',1,1)");
                dt = SportsBook.Data.Db.Query("SELECT TOP 1 * FROM PromptPaySettings ORDER BY Id");
            }
            return View("~/Views/Admin/PromptPay/Index.cshtml", dt.Rows[0]);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult PromptPaySave(string IsEnabled, string AccountType, string AccountId,
                                  string MerchantName, string MerchantCity,
                                  string UseDynamic, string EmbedBookingId)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            if (!SportsBook.Services.PromptPayService.TryNormalizeAccount(AccountType, AccountId,
                    out var normalized, out var err))
            {
                TempData["err"] = "Account ID ไม่ถูกต้อง: " + err;
                return RedirectToAction("PromptPay");
            }

            Db.Execute(@"
        UPDATE PromptPaySettings SET
            IsEnabled=@en, AccountType=@t, AccountId=@id,
            MerchantName=@mn, MerchantCity=@mc,
            UseDynamic=@dy, EmbedBookingId=@eb, UpdatedAt=GETUTCDATE()
        WHERE Id=(SELECT TOP 1 Id FROM PromptPaySettings ORDER BY Id)",
                new SqlParameter("@en", IsEnabled == "on" ? 1 : 0),
                new SqlParameter("@t", AccountType ?? "MOBILE"),
                new SqlParameter("@id", normalized),
                new SqlParameter("@mn", (object)(MerchantName ?? "").Trim()),
                new SqlParameter("@mc", (object)(MerchantCity ?? "").Trim()),
                new SqlParameter("@dy", UseDynamic == "on" ? 1 : 0),
                new SqlParameter("@eb", EmbedBookingId == "on" ? 1 : 0)
            );

            TempData["ok"] = "บันทึก PromptPay แล้ว";
            return RedirectToAction("PromptPay");
        }




        // ======= REPORT (like History) - using dbo.Bookings =======
        [HttpGet]
        public ActionResult Reports(string from = null, string to = null, string status = "", string FullName = "", string court = "")
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            // Expect tables: Bookings, Users (UserId, FullName), Courts (CourtId, CourtName)
            var sql =
                                "SELECT b.BookingDate, b.StartTime, b.EndTime, ISNULL(c.CourtName, '') AS CourtName, b.Status, b.TotalAmount, ISNULL(u.FullName, '') AS FullName, " +
                "b.BookingId, b.UserId, b.CourtId, b.PaidAt " +
                "FROM dbo.Bookings b " +
                "LEFT JOIN dbo.Users u ON u.UserId = b.UserId " +
                "LEFT JOIN dbo.Courts c ON c.CourtId = b.CourtId " +
                "WHERE 1=1";
            var ps = new List<SqlParameter>();

            DateTime d1, d2;
            if (!string.IsNullOrWhiteSpace(from) && DateTime.TryParse(from, out d1))
            { sql += " AND b.BookingDate >= @f"; ps.Add(new SqlParameter("@f", d1.Date)); }
            if (!string.IsNullOrWhiteSpace(to) && DateTime.TryParse(to, out d2))
            { sql += " AND b.BookingDate <= @t"; ps.Add(new SqlParameter("@t", d2.Date)); }

            if (!string.IsNullOrWhiteSpace(status))
            { sql += " AND b.Status = @s"; ps.Add(new SqlParameter("@s", status)); }

            if (!string.IsNullOrWhiteSpace(FullName))
            { sql += " AND ISNULL(u.FullName,'') LIKE @b"; ps.Add(new SqlParameter("@b", "%" + FullName.Trim() + "%")); }

            if (!string.IsNullOrWhiteSpace(court))
            { sql += " AND ISNULL(c.CourtName,'') LIKE @c"; ps.Add(new SqlParameter("@c", "%" + court.Trim() + "%")); }

            sql += " ORDER BY b.BookingDate DESC, c.CourtName, b.StartTime";

            DataTable dt;
            try { dt = Db.Query(sql, ps.ToArray()); }
            catch
            {
                // Fallback empty structure
                dt = new DataTable();
                dt.Columns.Add("BookingDate", typeof(DateTime));
                dt.Columns.Add("StartTime", typeof(TimeSpan));
                dt.Columns.Add("EndTime", typeof(TimeSpan));
                dt.Columns.Add("CourtName", typeof(string));
                dt.Columns.Add("Status", typeof(string));
                dt.Columns.Add("TotalAmount", typeof(decimal));
                dt.Columns.Add("FullName", typeof(string));
                dt.Columns.Add("BookingId", typeof(int));
                dt.Columns.Add("UserId", typeof(int));
                dt.Columns.Add("CourtId", typeof(int));
                dt.Columns.Add("PaidAt", typeof(DateTime));
            }

            ViewBag.From = from;
            ViewBag.To = to;
            ViewBag.Status = status;
            ViewBag.FullName = FullName;
            ViewBag.Court = court;

            return View("~/Views/Admin/Reports/Index.cshtml", dt);
        }

        // ===== CSV =====
        [HttpGet]
        public ActionResult ReportsCsv(string from = null, string to = null, string status = "", string FullName = "", string court = "")
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var dt = GetReportData(from, to, status, FullName, court);

            var sb = new StringBuilder();
            sb.AppendLine("วันที่,สนาม,เวลา,ผู้จอง,สถานะ,ยอด");

            foreach (DataRow r in dt.Rows)
            {
                var date = SafeDate(r, "BookingDate");
                var timeStr = TimeRangeText(r);
                var courtName = SafeString(r, "CourtName");
                var who = SafeString(r, "FullName");
                var statusText = SafeString(r, "Status");
                var amt = SafeDecimal(r, "TotalAmount");

                sb.Append(EscapeCsv(date.ToString("dd/MM/yyyy"))).Append(",");
                sb.Append(EscapeCsv(courtName)).Append(",");
                sb.Append(EscapeCsv(timeStr)).Append(",");
                sb.Append(EscapeCsv(who)).Append(",");
                sb.Append(EscapeCsv(statusText)).Append(",");
                sb.Append(EscapeCsv(amt.ToString("0.00"))).AppendLine();
            }

            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            return File(bytes, "text/csv", "booking_report.csv");
        }

        // ===== Excel (HTML table trick, opens in Excel) =====
        [HttpGet]
        public ActionResult ReportsExcel(string from = null, string to = null, string status = "", string FullName = "", string court = "")
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var dt = GetReportData(from, to, status, FullName, court);

            var sb = new StringBuilder();
            sb.Append("<html><meta http-equiv='Content-Type' content='text/html; charset=UTF-8' />");
            sb.Append("<table border='1' cellspacing='0' cellpadding='4'>");
            sb.Append("<tr><th>วันที่</th><th>สนาม</th><th>เวลา</th><th>ผู้จอง</th><th>สถานะ</th><th>ยอด</th></tr>");
            foreach (DataRow r in dt.Rows)
            {
                var date = SafeDate(r, "BookingDate");
                var timeStr = TimeRangeText(r);
                var courtName = SafeString(r, "CourtName");
                var who = SafeString(r, "FullName");
                var statusText = SafeString(r, "Status");
                var amt = SafeDecimal(r, "TotalAmount");

                sb.Append("<tr>");
                sb.Append("<td>").Append(HttpUtility.HtmlEncode(date.ToString("dd/MM/yyyy"))).Append("</td>");
                sb.Append("<td>").Append(HttpUtility.HtmlEncode(courtName)).Append("</td>");
                sb.Append("<td>").Append(HttpUtility.HtmlEncode(timeStr)).Append("</td>");
                sb.Append("<td>").Append(HttpUtility.HtmlEncode(who)).Append("</td>");
                sb.Append("<td>").Append(HttpUtility.HtmlEncode(statusText)).Append("</td>");
                sb.Append("<td style='mso-number-format:\\#\\,\\#\\#0\\.00;'>").Append(HttpUtility.HtmlEncode(amt.ToString("0.00"))).Append("</td>");
                sb.Append("</tr>");
            }
            sb.Append("</table></html>");

            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            return File(bytes, "application/vnd.ms-excel", "booking_report.xls");
        }

        // ===== Helpers =====
        private DataTable GetReportData(string from, string to, string status, string FullName, string court)
        {
            var sql =
                "SELECT b.BookingDate, b.StartTime, b.EndTime, ISNULL(c.CourtName,'') AS CourtName, b.Status, b.TotalAmount, ISNULL(u.FullName,'') AS FullName " +
                "FROM dbo.Bookings b " +
                "LEFT JOIN dbo.Users u ON u.UserId = b.UserId " +
                "LEFT JOIN dbo.Courts c ON c.CourtId = b.CourtId " +
                "WHERE 1=1";
            var ps = new List<SqlParameter>();
            DateTime d1, d2;
            if (!string.IsNullOrWhiteSpace(from) && DateTime.TryParse(from, out d1))
            { sql += " AND b.BookingDate >= @f"; ps.Add(new SqlParameter("@f", d1.Date)); }
            if (!string.IsNullOrWhiteSpace(to) && DateTime.TryParse(to, out d2))
            { sql += " AND b.BookingDate <= @t"; ps.Add(new SqlParameter("@t", d2.Date)); }
            if (!string.IsNullOrWhiteSpace(status))
            { sql += " AND b.Status = @s"; ps.Add(new SqlParameter("@s", status)); }
            if (!string.IsNullOrWhiteSpace(FullName))
            { sql += " AND ISNULL(u.FullName,'') LIKE @b"; ps.Add(new SqlParameter("@b", "%" + FullName.Trim() + "%")); }
            if (!string.IsNullOrWhiteSpace(court))
            { sql += " AND ISNULL(c.CourtName,'') LIKE @c"; ps.Add(new SqlParameter("@c", "%" + court.Trim() + "%")); }
            sql += " ORDER BY b.BookingDate DESC, c.CourtName, b.StartTime";

            DataTable dt;
            try { dt = Db.Query(sql, ps.ToArray()); }
            catch
            {
                dt = new DataTable();
                dt.Columns.Add("BookingDate", typeof(DateTime));
                dt.Columns.Add("StartTime", typeof(TimeSpan));
                dt.Columns.Add("EndTime", typeof(TimeSpan));
                dt.Columns.Add("CourtName", typeof(string));
                dt.Columns.Add("Status", typeof(string));
                dt.Columns.Add("TotalAmount", typeof(decimal));
                dt.Columns.Add("FullName", typeof(string));
            }
            return dt;
        }


        private static string EscapeCsv(string s)
        {
            if (s == null) return "";
            if (s.IndexOf('\"') >= 0 || s.IndexOf(',') >= 0 || s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0)
            {
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            }
            return s;
        }

        private static DateTime SafeDate(DataRow r, string col)
        {
            try
            {
                if (r[col] is DateTime) return (DateTime)r[col];
                return Convert.ToDateTime(r[col]);
            }
            catch { return DateTime.MinValue; }
        }

        private static string TimeRangeText(DataRow r)
        {
            TimeSpan st, en;
            try
            {
                st = r["StartTime"] is TimeSpan ? (TimeSpan)r["StartTime"] : TimeSpan.Parse(Convert.ToString(r["StartTime"]));
            }
            catch { st = TimeSpan.Zero; }
            try
            {
                en = r["EndTime"] is TimeSpan ? (TimeSpan)r["EndTime"] : TimeSpan.Parse(Convert.ToString(r["EndTime"]));
            }
            catch { en = TimeSpan.Zero; }

            if (en < st) en = en.Add(new TimeSpan(24, 0, 0));
            return st.ToString(@"hh\:mm") + " - " + en.ToString(@"hh\:mm");
        }

        private static string SafeString(DataRow r, string col)
        {
            try { return Convert.ToString(r[col]); } catch { return ""; }
        }

        private static decimal SafeDecimal(DataRow r, string col)
        {
            try { return Convert.ToDecimal(r[col]); } catch { return 0m; }
        }

    }
}

