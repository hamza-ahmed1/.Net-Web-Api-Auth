using System.ComponentModel.DataAnnotations;

namespace Auth.Model.Entities
{
    public class RoleScreenPermission
    {
        public Guid Id { get; set; }

        [Required]
        [StringLength(80)]
        public string RoleName { get; set; } = string.Empty;

        [Required]
        [StringLength(80)]
        public string Screen { get; set; } = string.Empty;

        public bool CanRead { get; set; }
        public bool CanCreate { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanDelete { get; set; }
    }
}
