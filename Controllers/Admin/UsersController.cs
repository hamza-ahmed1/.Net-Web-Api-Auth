using Auth.Model.Entities;
using Auth.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Controllers.Admin
{
    [ApiController]
    [Route("api/users")]
    [Authorize(Roles = "Admin")]
    public class UsersController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _users;
        private readonly RoleManager<IdentityRole> _roles;
        private readonly PasswordLinkService _passwordLinks;

        public UsersController(UserManager<ApplicationUser> users, RoleManager<IdentityRole> roles, PasswordLinkService passwordLinks)
        {
            _users = users;
            _roles = roles;
            _passwordLinks = passwordLinks;
        }

        [HttpGet]
        public async Task<IActionResult> List()
        {
            var people = await _users.Users.OrderBy(user => user.FullName).ToListAsync();
            var rows = new List<object>();
            foreach (var person in people)
            {
                var roles = await _users.GetRolesAsync(person);
                if (roles.Contains("Student")) continue;
                rows.Add(new
                {
                    id = person.Id,
                    fullName = person.FullName,
                    email = person.Email,
                    roles
                });
            }
            return Ok(rows);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateStaffUserDto dto)
        {
            var fullName = dto.FullName?.Trim() ?? string.Empty;
            var email = dto.Email?.Trim() ?? string.Empty;
            var role = dto.Role?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(fullName))
                return BadRequest(new { message = "Enter the user name." });
            if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
                return BadRequest(new { message = "Enter a valid email." });
            if (string.IsNullOrWhiteSpace(role) || !await _roles.RoleExistsAsync(role))
                return BadRequest(new { message = "Choose a role that exists." });
            if (role is "Student" or "Teacher" or "HOD")
                return BadRequest(new { message = "Choose a staff role. Students, teachers, and HOD are added on their own screens." });

            if (await _users.FindByEmailAsync(email) != null)
                return BadRequest(new { message = "A user with this email already exists." });

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName
            };

            var createResult = await _users.CreateAsync(user, PasswordLinkService.NewPassword());
            if (!createResult.Succeeded)
                return BadRequest(new { message = string.Join(" ", createResult.Errors.Select(error => error.Description)) });

            var roleResult = await _users.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                await _users.DeleteAsync(user);
                return BadRequest(new { message = string.Join(" ", roleResult.Errors.Select(error => error.Description)) });
            }

            var emailSent = await _passwordLinks.SendAsync(user, firstTime: true);
            return Ok(new
            {
                id = user.Id,
                fullName = user.FullName,
                email = user.Email,
                roles = await _users.GetRolesAsync(user),
                emailSent
            });
        }

        [HttpPut("{id}/role")]
        public async Task<IActionResult> SetRole(string id, [FromBody] SetRoleDto dto)
        {
            var user = await _users.FindByIdAsync(id);
            if (user == null) return NotFound(new { message = "User not found." });
            if (string.IsNullOrWhiteSpace(dto.Role) || !await _roles.RoleExistsAsync(dto.Role))
                return BadRequest(new { message = "Choose a role that exists." });
            if (dto.Role is "Student" or "HOD")
                return BadRequest(new { message = "Choose a staff role. Student and HOD are managed on their own screens." });

            var current = await _users.GetRolesAsync(user);
            if (current.Contains("Student"))
                return BadRequest(new { message = "A student account cannot be changed here." });
            if (current.Contains("Admin") && dto.Role != "Admin")
            {
                var admins = await _users.GetUsersInRoleAsync("Admin");
                if (admins.Count <= 1) return BadRequest(new { message = "The last admin account cannot be changed." });
            }

            foreach (var role in current.Where(role => role != dto.Role))
                await _users.RemoveFromRoleAsync(user, role);
            if (!await _users.IsInRoleAsync(user, dto.Role))
                await _users.AddToRoleAsync(user, dto.Role);

            return Ok(new { roles = await _users.GetRolesAsync(user) });
        }
    }

    public class SetRoleDto
    {
        public string Role { get; set; } = string.Empty;
    }

    public class CreateStaffUserDto
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
    }
}
