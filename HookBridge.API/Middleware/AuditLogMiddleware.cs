using System.Security.Claims;
using HookBridge.API.Data;
using HookBridge.API.Entities;

namespace HookBridge.API.Middleware;

public sealed class AuditLogMiddleware(RequestDelegate next,ILogger<AuditLogMiddleware> logger)
{
    public async Task Invoke(HttpContext context,AppDbContext db)
    {
        await next(context);
        if(context.Request.Method is not ("POST" or "PUT" or "PATCH" or "DELETE"))return;
        Guid? tenantId=null;
        if(context.Items.TryGetValue("TenantId",out var item)&&item is Guid apiTenant)tenantId=apiTenant;
        else if(Guid.TryParse(context.User.FindFirstValue("tenantId"),out var claimTenant))tenantId=claimTenant;
        if(tenantId==null)return;
        Guid? userId=Guid.TryParse(context.User.FindFirstValue("sub"),out var parsedUser)?parsedUser:null;
        try
        {
            db.AuditLogs.Add(new AuditLog{TenantId=tenantId.Value,UserId=userId,Action=context.Request.Method,Resource=context.Request.Path.Value??"/",StatusCode=context.Response.StatusCode});
            await db.SaveChangesAsync(context.RequestAborted);
        }
        catch(Exception ex) when(ex is not OperationCanceledException){logger.LogError(ex,"Could not write the audit record for {Path}",context.Request.Path);}
    }
}
