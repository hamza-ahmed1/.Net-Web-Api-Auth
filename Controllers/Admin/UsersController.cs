using Auth.Data;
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
        private readonly ApplicationDbContext _db;

        public UsersController(UserManager<ApplicationUser> users, RoleManager<IdentityRole> roles, ApplicationDbContext db)
        {
            _users = users;
            _roles = roles;
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> List()
        {
            var people = await _users.Users.OrderBy(user => user.FullName).ToListAsync();
            var rows = new List<object>();
            foreach (var person in people)
            {
                rows.Add(new
                {
                    id = person.Id,
                    fullName = person.FullName,
                    email = person.Email,
                    roles = await _users.GetRolesAsync(person)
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

            var current = await _users.GetRolesAsync(user);
            if (current.Contains("Admin") && dto.Role != "Admin")
            {
                var admins = await _users.GetUsersInRoleAsync("Admin");
                if (admins.Count <= 1) return BadRequest(new { message = "The last admin account cannot be changed." });
            }

            var teacher = await _db.Teachers.FirstOrDefaultAsync(item => item.UserId == user.Id);
            if (teacher != null && dto.Role == "HOD" && !current.Contains("HOD"))
            {
                await _users.RemoveFromRoleAsync(user, "Teacher");
                await _users.AddToRoleAsync(user, "HOD");
            }
            else if (teacher != null && dto.Role == "Teacher" && current.Contains("HOD"))
            {
                await _users.RemoveFromRoleAsync(user, "HOD");
                if (!await _users.IsInRoleAsync(user, "Teacher")) await _users.AddToRoleAsync(user, "Teacher");
            }
            else
            {
                foreach (var role in current.Where(role => role != dto.Role))
                    await _users.RemoveFromRoleAsync(user, role);
                if (!await _users.IsInRoleAsync(user, dto.Role))
                    await _users.AddToRoleAsync(user, dto.Role);
            }

            return Ok(new { roles = await _users.GetRolesAsync(user) });
        }
    }

    public class SetRoleDto
    {
        public string Role { get; set; } = string.Empty;
    }
}
