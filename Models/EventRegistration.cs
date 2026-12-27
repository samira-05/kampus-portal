using System.ComponentModel.DataAnnotations;

namespace KampusPortal.Models
{
    public class EventRegistration
    {
        public int Id { get; set; }

        [Required]
        public int EventId { get; set; }
        public Event? Event { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;
        public ApplicationUser? User { get; set; }

        public DateTime RegisteredAt { get; set; } = DateTime.Now;
    }
}