using System;
using System.Collections.Generic;
using System.Linq;

namespace SportsBook.Models
{
    public class TimelineCell
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public string TimeLabel { get; set; }
        public TimeSpan Start { get; set; } 
        public bool IsBooked { get; set; }
        public string FullName { get; set; }
        public int? BookingId { get; set; }
    }

    

    public class CourtRow
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public bool IsClosed { get; set; }     // <== เพิ่ม
        public List<TimelineCell> Cells { get; set; }
    }

    public class BookingSummaryViewModel
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public DateTime Date { get; set; }
        public TimeSpan Start { get; set; }
        public TimeSpan End { get; set; }
        public decimal Amount { get; set; }
        public string PromptPayPayload { get; set; }
        public string PaymentMethod { get; set; }

        // NEW: ใช้ตอนต้องแสดง QR ฝั่งเซิร์ฟเวอร์ที่อิงเลขการจอง
        public int? BookingId { get; set; }
    }
    public class TimelineRow
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public bool IsClosed { get; set; }     // <== เพิ่ม
        public List<TimelineCell> Cells { get; set; }
    }

    public partial class HomeViewModel
    {

        public DateTime Date { get; set; }

        // เวลาเริ่ม/สิ้นสุดของไทม์ไลน์ (เป็น DateTime ในวันนั้นเลย เพื่อใช้ AddMinutes ได้ตรงๆ)
        public DateTime Open { get; set; }
        public DateTime Close { get; set; }

        // นาทีต่อช่อง (เช่น 30)
        public int SlotMinutes { get; set; } = 30;

        // ใช้สำหรับ colspan / render รวดเร็ว
        public List<DateTime> TimeLabels { get; set; } = new List<DateTime>();

        public List<CourtRowVm> Rows { get; set; } = new List<CourtRowVm>();   // <— เพิ่มตัวนี้
    }

    
}
