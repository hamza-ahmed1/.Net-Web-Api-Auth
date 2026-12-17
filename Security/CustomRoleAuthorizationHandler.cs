using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;

namespace Auth.Security
{
    /// <summary>
    /// Lets a custom role through an existing role check when the screen permission already allowed the request.
    /// Admin, HOD, Teacher, and Student still use the built-in role checks.
    /// </summary>
    public class CustomRoleAuthorizationHandler : AuthorizationHandler<RolesAuthorizationRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, RolesAuthorizationRequirement requirement)
        {
            var roles = context.User.FindAll(ClaimTypes.Role).Select(claim => claim.Value);
            if (roles.Any(ScreenAccess.IsBuiltIn)) return Task.CompletedTask;

            if (context.Resource is HttpContext http && http.Items.ContainsKey(CustomRoleAccessMiddleware.AllowedItemKey))
                context.Succeed(requirement);

            return Task.CompletedTask;
        }
    }
}
