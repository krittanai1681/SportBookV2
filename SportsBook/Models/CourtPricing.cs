using System;

namespace SportsBook.Models
{
    public class CourtPricing
    {
        public int PricingId { get; set; }
        public int CourtId { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal PricePerHour { get; set; }
        public bool IsDeleted { get; set; }
    }
}
