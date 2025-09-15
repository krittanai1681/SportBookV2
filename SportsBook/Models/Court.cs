using System;

namespace SportsBook.Models
{
    public class Court
    {
        public int CourtId { get; set; }
        public string CourtName { get; set; }
        public TimeSpan OpenTime { get; set; }
        public TimeSpan CloseTime { get; set; }
        public bool IsDeleted { get; set; }
        public bool IsClosed { get; set; } // NEW: ใช้งานร่วมกับปุ่ม “ปิดสนามชั่วคราว”
    }
}
