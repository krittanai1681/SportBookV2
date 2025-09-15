using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Web.Mvc;
using SportsBook.Data;
using SportsBook.Models;

namespace SportsBook.Controllers
{
    public class HomeController : Controller
    {
        public ActionResult Index(DateTime? date)
        {
            var d = (date ?? DateTime.Today).Date;

            // เวลาเปิด-ปิดครอบคลุมสุดจาก Courts
            var dt = Db.Query(@"SELECT MIN(OpenTime) AS MinOpen, MAX(CloseTime) AS MaxClose 
                                FROM Courts WHERE IsDeleted=0");
            var openTs = (TimeSpan)(dt.Rows[0]["MinOpen"] ?? new TimeSpan(6, 0, 0));
            var closeTs = (TimeSpan)(dt.Rows[0]["MaxClose"] ?? new TimeSpan(23, 0, 0));

            var vm = new HomeViewModel
            {
                Date = d,
                Open = d + openTs,
                Close = d + closeTs,
                SlotMinutes = 30
            };

            // สร้างหัวคอลัมน์เวลา (06:00, 06:30, ...)
            var totalMins = (int)(vm.Close - vm.Open).TotalMinutes;
            var slots = Math.Max(0, totalMins / vm.SlotMinutes);
            vm.TimeLabels = Enumerable.Range(0, slots)
                                      .Select(i => vm.Open.AddMinutes(i * vm.SlotMinutes))
                                      .ToList();

            // ดึงรายชื่อคอร์ท
            var courts = Db.Query(@"SELECT CourtId, CourtName, IsClosed 
                                    FROM Courts WHERE IsDeleted=0 ORDER BY CourtName");

            // ดึงการจองของวันนั้น
            var bookings = Db.Query(@"
                                    SELECT b.BookingId, b.CourtId, b.StartTime, b.EndTime, b.Status, u.FullName, u.Phone
                                    FROM Bookings b
                                    LEFT JOIN Users u ON u.UserId = b.UserId
                                    WHERE b.BookingDate=@d AND b.Status<>N'ยกเลิก'",
                                     new SqlParameter("@d", d));

            // เตรียม map การจองรายคอร์ท
            var byCourt = bookings.AsEnumerable()
                                  .GroupBy(r => r.Field<int>("CourtId"))
                                  .ToDictionary(g => g.Key, g => g.ToList());

            // สร้างแถวต่อคอร์ท + เติมเซลล์
            foreach (DataRow cr in courts.Rows)
            {
                var row = new CourtRowVm
                {
                    CourtId = cr.Field<int>("CourtId"),
                    CourtName = Convert.ToString(cr["CourtName"]),
                    IsClosed = Convert.ToBoolean(cr["IsClosed"])
                };

                // เตรียมเซลล์ว่างตามจำนวนช่อง
                for (int i = 0; i < vm.TimeLabels.Count; i++)
                {
                    row.Cells.Add(new TimeCellVm
                    {
                        TimeLabel = vm.TimeLabels[i].ToString("HH:mm"),
                        IsBooked = false,
                        FullName = null
                    });
                }

                // ทำเครื่องหมายช่วงที่ถูกจอง
                if (byCourt.TryGetValue(row.CourtId, out var list))
                {
                    foreach (var r in list)
                    {
                        var st = r.Field<TimeSpan>("StartTime");
                        var en = r.Field<TimeSpan>("EndTime");
                        var who = Convert.ToString(r["FullName"]);

                        // แปลงเป็น index ช่อง
                        int startIdx = (int)Math.Floor((st - vm.Open.TimeOfDay).TotalMinutes / vm.SlotMinutes);
                        int endIdx = (int)Math.Ceiling((en - vm.Open.TimeOfDay).TotalMinutes / vm.SlotMinutes);

                        startIdx = Math.Max(0, startIdx);
                        endIdx = Math.Min(vm.TimeLabels.Count, endIdx);

                        for (int i = startIdx; i < endIdx; i++)
                        {
                            if (i >= 0 && i < row.Cells.Count)
                            {
                                row.Cells[i].IsBooked = true;
                                row.Cells[i].FullName = who;
                                row.Cells[i].Phone = Convert.ToString(r["Phone"]);
                                row.Cells[i].BookingId = Convert.ToInt32(r["BookingId"]);
                            }
                        }
                    }
                }

                vm.Rows.Add(row);
            }

            return View(vm);
        }
   
}
}
