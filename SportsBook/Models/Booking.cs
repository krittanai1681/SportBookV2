using System;

namespace SportsBook.Models
{
    public class Booking
    {
        public int BookingId { get; set; }
        public int UserId { get; set; }
        public int CourtId { get; set; }
        public DateTime BookingDate { get; set; } // date-only; time parts in StartTime/EndTime
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public string Status { get; set; } // รอชำระ, ยืนยัน, ยกเลิก
        public decimal TotalAmount { get; set; }
        public string PaymentMethod { get; set; } // PromptPay, CreditCard, etc.
        public string PaymentRef { get; set; }
        public byte[] Slip { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}
