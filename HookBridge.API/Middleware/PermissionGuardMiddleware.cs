using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Middleware;

public sealed class PermissionGuardMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext context,HookBridge.API.Data.AppDbContext db)
    {
        if(context.User.Identity?.IsAuthenticated!=true){await next(context);return;}
        if(!Guid.TryParse(context.User.FindFirstValue("tenantId"),out var tenantId)||!Guid.TryParse(context.User.FindFirstValue("sub"),out var userId)){context.Response.StatusCode=403;return;}
        var member=await db.Users.AsNoTracking().Where(x=>x.TenantId==tenantId&&x.Id==userId).Select(x=>new{x.Role,x.RolePermissionsJson}).SingleOrDefaultAsync(context.RequestAborted);
        if(member==null){context.Response.StatusCode=403;return;}
        string[] permissions;try{permissions=System.Text.Json.JsonSerializer.Deserialize<string[]>(member.RolePermissionsJson)??[];}catch(System.Text.Json.JsonException){permissions=[];}
        if(context.User.HasClaim("permission","support:read"))
        {
            if(!permissions.Contains("support:read",StringComparer.OrdinalIgnoreCase)||!await db.SupportAccessGrants.AsNoTracking().AnyAsync(x=>x.TenantId==tenantId&&x.UserId==userId&&x.RevokedAt==null&&x.ExpiresAt>DateTime.UtcNow,context.RequestAborted)){context.Response.StatusCode=403;return;}
            if(context.Request.Method is not("GET" or "HEAD")){context.Response.StatusCode=403;await context.Response.WriteAsJsonAsync(new{title="Support access is read only",status=403});return;}
            await next(context);return;
        }
        if(member.Role=="Admin"){await next(context);return;}
        var path=context.Request.Path.Value??string.Empty;var method=context.Request.Method;string? permission=null;
        if(path.StartsWith("/api/team",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="team:manage";
        else if(path.StartsWith("/api/keys",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="keys:manage";
        else if(path.StartsWith("/api/endpoints",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="endpoints:manage";
        else if(path.StartsWith("/api/deliveries",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="deliveries:replay";
        else if(path.StartsWith("/api/platform",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="workspace:manage";
        else if(path.StartsWith("/api/enterprise",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="workspace:manage";
        else if(path.StartsWith("/api/advanced/team",StringComparison.OrdinalIgnoreCase))permission="team:manage";
        else if(path.StartsWith("/api/advanced/endpoints",StringComparison.OrdinalIgnoreCase))permission="endpoints:manage";
        else if(path.StartsWith("/api/advanced/deliveries",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="deliveries:replay";
        else if(path.StartsWith("/api/advanced/billing",StringComparison.OrdinalIgnoreCase)&&method!="GET")permission="workspace:manage";
        if(permission==null||permissions.Contains(permission,StringComparer.OrdinalIgnoreCase)){await next(context);return;}
        context.Response.StatusCode=403;await context.Response.WriteAsJsonAsync(new{type="about:blank",title="Forbidden",status=403,detail=$"The {permission} permission is required."});
    }
}

