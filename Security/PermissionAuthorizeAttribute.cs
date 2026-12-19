using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using HazelnutVeb.Models;

namespace HazelnutVeb.Security;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class PermissionAuthorizeAttribute : Attribute, IAuthorizationFilter
{
    public PermissionAuthorizeAttribute(string permission)
    {
        Permission = permission;
    }

    public string Permission { get; }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
        {
            context.Result = new ChallengeResult("Cookies");
            return;
        }

        if (!context.HttpContext.User.HasClaim("permission", Permission))
        {
            context.Result = new ForbidResult("Cookies");
        }
    }
}
