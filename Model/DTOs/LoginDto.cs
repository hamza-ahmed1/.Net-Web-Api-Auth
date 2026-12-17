using System.ComponentModel.DataAnnotations;

namespace Auth.Model.DTOs
{
    public class LoginDto
    {
        /// <summary>Student code, teacher identification number, or email.</summary>
        public string? Identifier { get; set; }

        /// <summary>Older clients still post Email. A code is accepted here too.</summary>
        public string? Email { get; set; }

        [Required]
        public string Password { get; set; } = string.Empty;

        public string LoginId => (Identifier ?? Email ?? "").Trim();
    }
}
