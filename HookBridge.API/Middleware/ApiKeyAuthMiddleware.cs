using HookBridge.API.Data;
using HookBridge.API.Entities;
using HookBridge.API.Services;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Middleware;

public sealed class ApiKeyAuthMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext context,AppDbContext db)
    {
        if(!context.Request.Path.StartsWithSegments("/api/v1/events")){await next(context);return;}
        var raw=context.Request.Headers["X-API-Key"].FirstOrDefault();
        if(string.IsNullOrWhiteSpace(raw)){context.Response.StatusCode=401;return;}
        var key=await db.ApiKeys.AsNoTracking().SingleOrDefaultAsync(x=>x.KeyHash==AuthService.Hash(raw)&&x.RevokedAt==null&&x.Scopes.Contains("events:write"),context.RequestAborted);
        if(key==null||key.ExpiresAt is DateTime expires&&expires<=DateTime.UtcNow){context.Response.StatusCode=401;return;}
        var allowed=key.AllowedIpAddresses.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var ip=context.Connection.RemoteIpAddress?.MapToIPv4().ToString();
        if(allowed.Length>0&&(ip==null||!allowed.Contains(ip,StringComparer.OrdinalIgnoreCase))){context.Response.StatusCode=403;return;}
        var now=DateTime.UtcNow;var window=new DateTime(now.Year,now.Month,now.Day,now.Hour,now.Minute,0,DateTimeKind.Utc);
        var changed=await db.ApiKeyRateWindows.Where(x=>x.ApiKeyId==key.Id&&x.WindowStart==window).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RequestCount,x=>x.RequestCount+1),context.RequestAborted);
        if(changed==0)
        {
            db.ApiKeyRateWindows.Add(new ApiKeyRateWindow{ApiKeyId=key.Id,WindowStart=window,RequestCount=1});
            try{await db.SaveChangesAsync(context.RequestAborted);}
            catch(DbUpdateException){db.ChangeTracker.Clear();await db.ApiKeyRateWindows.Where(x=>x.ApiKeyId==key.Id&&x.WindowStart==window).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.RequestCount,x=>x.RequestCount+1),context.RequestAborted);}
        }
        var count=await db.ApiKeyRateWindows.AsNoTracking().Where(x=>x.ApiKeyId==key.Id&&x.WindowStart==window).Select(x=>x.RequestCount).SingleAsync(context.RequestAborted);
        if(count>key.RateLimitPerMinute){context.Response.StatusCode=429;context.Response.Headers.RetryAfter="60";await context.Response.WriteAsJsonAsync(new{title="Rate limit exceeded",status=429,detail="This API key exceeded its per-minute event limit."},context.RequestAborted);return;}
        context.Items["TenantId"]=key.TenantId;context.Items["Environment"]=key.Environment;
        await db.ApiKeys.Where(x=>x.Id==key.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.LastUsedAt,DateTime.UtcNow),context.RequestAborted);
        await next(context);
    }
}
