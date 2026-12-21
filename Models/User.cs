using System;
using System.ComponentModel.DataAnnotations;

namespace HazelnutVeb.Models
{
    public class User
    {
        [Key]
        public int Id { get; set; }

        public string? FullName { get; set; }

        [StringLength(256)]
        public string? Email { get; set; }

        public string? PasswordHash { get; set; }

        public string Role { get; set; } = "Client";

        public string? FcmToken { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime? NameLastChangedAt { get; set; }

        // Changing this value invalidates the user's existing cookie on the next request.
        public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");
    }
}
