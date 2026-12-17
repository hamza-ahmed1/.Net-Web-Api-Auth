using System.Security.Claims;
using Auth.Data;
using Microsoft.EntityFrameworkCore;

namespace Auth.Security
{
    public class CustomRoleAccessMiddleware(RequestDelegate next)
    {
        public const string AllowedItemKey = "custom-role-allowed";

        public async Task InvokeAsync(HttpContext context, ApplicationDbContext db)
        {
            var user = context.User;
            if (user.Identity?.IsAuthenticated != true)
            {
                await next(context);
                return;
            }

            var roles = user.FindAll(ClaimTypes.Role).Select(claim => claim.Value).Distinct().ToList();
            if (roles.Count == 0 || roles.Any(ScreenAccess.IsBuiltIn))
            {
                await next(context);
                return;
            }

            var screen = ScreenAccess.ScreenFor(context.Request.Path.Value ?? "");
            var rows = await db.RoleScreenPermissions.AsNoTracking()
                .Where(row => roles.Contains(row.RoleName))
                .ToListAsync();

            if (!ScreenAccess.Allows(rows, screen, context.Request.Method, context.Request.Path.Value ?? ""))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = "This role cannot use that screen." });
                return;
            }

            context.Items[AllowedItemKey] = true;
            await next(context);
        }
    }
}
