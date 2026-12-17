using Auth.Data;
using Auth.Model.Entities;
using Auth.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Controllers.Admin
{
    [ApiController]
    [Route("api/roles")]
    [Authorize]
    public class RoleController : ControllerBase
    {

        private readonly IRoleService _roleService;
        private readonly ApplicationDbContext _db;
        public RoleController(IRoleService roleService, ApplicationDbContext db)
        {
            _roleService = roleService;
            _db = db;
        }


        [HttpGet]
        public async Task<IActionResult> Get() {
            return await _roleService.GetAllRoles();
        }


        [HttpPost]
        public async Task<IActionResult> Create([FromBody] string roleNameobj)
        {
            return await _roleService.CreateRole(roleNameobj);
        }

        [HttpGet("me")]
        public async Task<IActionResult> MyPermissions()
        {
            var roles = User.FindAll(System.Security.Claims.ClaimTypes.Role).Select(claim => claim.Value).ToList();
            var rows = await _db.RoleScreenPermissions.AsNoTracking().Where(row => roles.Contains(row.RoleName)).ToListAsync();
            return Ok(rows);
        }

        [HttpGet("permissions")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetPermissions() => Ok(await _db.RoleScreenPermissions.AsNoTracking().ToListAsync());

        [HttpPut("permissions/{roleName}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> SavePermissions(string roleName, [FromBody] List<RoleScreenPermission> rows)
        {
            if (roleName is "Admin" or "HOD" or "Teacher" or "Student")
                return BadRequest(new { message = "Built-in roles cannot be changed." });

            var existing = await _db.RoleScreenPermissions.Where(p => p.RoleName == roleName).ToListAsync();
            _db.RoleScreenPermissions.RemoveRange(existing);
            foreach (var row in rows.Where(row => row.CanRead || row.CanCreate || row.CanUpdate || row.CanDelete))
            {
                row.Id = Guid.NewGuid();
                row.RoleName = roleName;
                _db.RoleScreenPermissions.Add(row);
            }
            await _db.SaveChangesAsync();
            return Ok();
        }
    }
}
