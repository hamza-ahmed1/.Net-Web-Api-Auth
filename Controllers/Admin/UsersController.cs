using Auth.Model.Entities;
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

        public UsersController(UserManager<ApplicationUser> users, RoleManager<IdentityRole> roles)
        {
            _users = users;
            _roles = roles;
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
}
