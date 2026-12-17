using Auth.Model.Entities;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Auth.Model.DTOs.Teachers
{
    public class CreateTeacherDto
    {


        [Required]
        public string Email { get; set; } = string.Empty;
        [Required]
        public string FullName { get; set; } = string.Empty;
        [Required]
        [RegularExpression(@"^\d{5}-\d{7}-\d$", ErrorMessage = "CNIC must look like 12345-1234567-1.")]
        [StringLength(15)]
        public string CNIC { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^\+92\d{10}$", ErrorMessage = "Phone number must look like (+92) 300-1234567.")]
        public string PhoneNumber { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^\+92\d{10}$", ErrorMessage = "WhatsApp number must look like (+92) 300-1234567.")]
        public string WhatsAppNumber { get; set; } = string.Empty;

        [StringLength(300)]
        public string? PhotoUrl { get; set; }

        [Required]
        [StringLength(100)]
        public string Qualification { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        public string IdentificationNumber { get; set; } = string.Empty;

        [Required]
        public Guid DepartmentId { get; set; }

        [Required]
        public DateTime DateOfBirth { get; set; }

        [Required]
        public DateTime HireDate { get; set; }

        [Required]
        [StringLength(200)]
        public string Address { get; set; } = string.Empty;

        [Required]
        public decimal Salary { get; set; }

        public bool IsActive { get; set; } = true;

    }
}
