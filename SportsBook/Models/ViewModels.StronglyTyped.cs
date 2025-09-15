
using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsBook.Models
{

    public class BookingRowVm
    {
        public int BookingId { get; set; }
        public DateTime BookingDate { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string CourtName { get; set; }
        public string BookedBy { get; set; }
        public string Status { get; set; }
        public decimal Amount { get; set; }  // <-- base amount

        public string DateText => BookingDate.ToString("yyyy-MM-dd");
        public string TimeRangeText => $"{StartTime:hh\\:mm}-{EndTime:hh\\:mm}";

        // คำนวณจำนวนชั่วโมง (decimal)
        public double Hours => (EndTime - StartTime).TotalHours;

        // ถ้าจะโชว์แบบ "2 ชั่วโมง 30 นาที"
        public string HoursText
        {
            get
            {
                var span = EndTime - StartTime;
                if (span.TotalMinutes < 60)
                    return $"{span.TotalMinutes:0} นาที";
                if (span.Minutes == 0)
                    return $"{span.TotalHours:0} ชม.";
                return $"{span.Hours}.{span.Minutes} ชม.";
            }
        }

        public string StatusBadgeClass => Status == "ชำระแล้ว" ? "success"
                                         : Status == "รอชำระ" ? "warning"
                                         : Status == "ยกเลิก" ? "secondary"
                                         : "light";
        public bool HasSlip { get; set; }
        public string SlipUrl { get; set; }   // ใช้ generate <img> หรือ link

    }

    public class BookingHistoryVm
    {
        public IEnumerable<BookingRowVm> Rows { get; set; } = Enumerable.Empty<BookingRowVm>();
        public decimal TotalAmount => Rows?.Sum(r => r.Amount) ?? 0m;

        public string From { get; set; }
        public string To { get; set; }
        public string Status { get; set; }
        public string FullName { get; set; }
        public string Court { get; set; }

        public bool IsAdmin { get; set; }
        public int? CurrentUserId { get; set; }
        // เพิ่มบรรทัดนี้
        public int? CourtId { get; set; }
    }

    public class AdminBookingRowVm : BookingRowVm
    {
        // Explicitly redeclare to avoid compile errors if a stale partial class exists elsewhere
        public new decimal Amount { get; set; }
        public string SlipPath { get; set; } 

    }

    public class AdminBookingListVm
    {
        public IEnumerable<AdminBookingRowVm> Rows { get; set; } = Enumerable.Empty<AdminBookingRowVm>();
        public decimal TotalAmount => Rows?.Sum(r => r.Amount) ?? 0m;

        public string FilterFrom { get; set; }
        public string FilterTo { get; set; }
        public string Status { get; set; }
        public string FullName { get; set; }
        public string Court { get; set; }
    }

    public class PricingRowVm
    {
        public int PricingId { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal PricePerHour { get; set; }
    }

    public class CourtPricingVm
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public string Error { get; set; }
        public string Ok { get; set; }

        // For POST binding
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal PricePerHour { get; set; }

        public IEnumerable<PricingRowVm> Items { get; set; } = Enumerable.Empty<PricingRowVm>();
    }

    // 1. เซลล์เวลา (หนึ่งช่อง = 30 นาทีโดยค่าเริ่มต้น)
    public class TimeCellVm
    {
        public string TimeLabel { get; set; }    // "HH:mm"
        public bool IsBooked { get; set; }       // จองแล้ว?
        public string FullName { get; set; }     // ชื่อผู้จอง (ไว้แสดงในชิป)
        public string Phone { get; set; }      // <— add
        public int? BookingId { get; set; }    // <— optional
    }

    // 2. แถวต่อคอร์ท
    public class CourtRowVm
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public bool IsClosed { get; set; }
        public List<TimeCellVm> Cells { get; set; } = new List<TimeCellVm>();
    }


    public class BookingDayGroupVm
    {
        public DateTime Date { get; set; }
        public List<BookingRowVm> Items { get; set; } = new List<BookingRowVm>();

        // รวมยอดต่อวัน
        public decimal Subtotal => Items.Sum(x => x.Amount);
        // (เผื่อใช้) จำนวนนัดต่อวัน
        public int Count => Items.Count;
    }

    public class BookingHistoryGroupedVm
    {
        // กลุ่มตามวัน
        public List<BookingDayGroupVm> Groups { get; set; } = new List<BookingDayGroupVm>();

        // รวมทั้งหมดทุกวัน
        public decimal GrandTotal => Groups.Sum(g => g.Subtotal);

        // ฟิลเตอร์/คอนเท็กซ์ที่คอนโทรลเลอร์ตั้งค่าให้
        public string From { get; set; }          // yyyy-MM-dd
        public string To { get; set; }            // yyyy-MM-dd
        public string Status { get; set; }
        public string FullName { get; set; }
        public string Court { get; set; }
        public int? CourtId { get; set; }

        public bool IsAdmin { get; set; }
        public int? CurrentUserId { get; set; }
    }

    public class BookingDetailVm
    {
        public int BookingId { get; set; }
        public int UserId { get; set; }
        public string FullName { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }

        public int CourtId { get; set; }
        public string CourtName { get; set; }

        public DateTime BookingDate { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }

        public string Status { get; set; }
        public decimal TotalAmount { get; set; }
        public string PaymentMethod { get; set; }

        public bool HasSlip { get; set; }
        public DateTime? CreatedAt { get; set; }
        public DateTime? PaidAt { get; set; }

        // helpers
        public string DateText => BookingDate.ToString("yyyy-MM-dd");
        public string TimeRangeText => $"{StartTime:hh\\:mm}-{EndTime:hh\\:mm}";
        public double Hours => (EndTime - StartTime).TotalHours;
        public string StatusBadgeClass => Status == "ชำระแล้ว" ? "success"
                                       : Status == "รอชำระ" ? "warning"
                                       : Status == "ยกเลิก" ? "secondary"
                                       : "light";
    }


    public class CancellationPolicyVm
    {
        public int Id { get; set; }
        public bool IsEnabled { get; set; }
        public int HoursBeforeStart { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}
