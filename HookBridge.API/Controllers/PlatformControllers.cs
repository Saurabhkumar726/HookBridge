using System.Security.Claims;
using System.Security.Cryptography;
using HookBridge.API.Data;
using HookBridge.API.DTOs;
using HookBridge.API.Entities;
using HookBridge.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Controllers;

[ApiController,Authorize,Route("api/team")]
public sealed class TeamController(AppDbContext db,IPasswordResetEmailSender email,IConfiguration config):ControllerBase
{
    private Guid TenantId=>Guid.Parse(User.FindFirstValue("tenantId")!);
    [HttpGet] public async Task<IActionResult> List(CancellationToken ct)=>Ok(await db.Users.AsNoTracking().Where(x=>x.TenantId==TenantId).OrderBy(x=>x.CreatedAt).Select(x=>new{id=x.Id,x.Email,x.Role,x.CreatedAt}).ToListAsync(ct));
    [HttpGet("invitations")] public async Task<IActionResult> Invitations(CancellationToken ct)=>Ok(await db.TenantInvitations.AsNoTracking().Where(x=>x.TenantId==TenantId&&x.AcceptedAt==null&&x.ExpiresAt>DateTime.UtcNow).OrderByDescending(x=>x.CreatedAt).Select(x=>new{id=x.Id,x.Email,x.Role,x.ExpiresAt,x.CreatedAt}).ToListAsync(ct));
    [HttpPost("invitations")] public async Task<IActionResult> Invite(TeamInvitationRequest request,CancellationToken ct)
    {
        if(!User.IsInRole("Admin")&&!User.HasClaim("permission","team:manage")&&!User.HasClaim("permission","workspace:manage"))return Forbid();
        if(request.Role is not("Admin" or "Developer" or "Viewer"))return BadRequest("Role must be Admin, Developer, or Viewer.");
        var emailAddress=request.Email.Trim().ToLowerInvariant();
        if(await db.Users.AnyAsync(x=>x.TenantId==TenantId&&x.Email==emailAddress,ct))return Conflict("That user is already a member.");
        if(!email.IsConfigured)return Problem(statusCode:503,title:"Email delivery is not configured",detail:"Set Email:SmtpHost and Email:From before sending invitations.");
        var raw=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var invitation=new TenantInvitation{TenantId=TenantId,Email=emailAddress,Role=request.Role,TokenHash=AuthService.Hash(raw),ExpiresAt=DateTime.UtcNow.AddDays(3)};
        db.TenantInvitations.Add(invitation);await db.SaveChangesAsync(ct);
        var url=(config["App:PublicUrl"]??"http://localhost:5173").TrimEnd('/');
        await email.SendNoticeAsync(emailAddress,"Join a HookBridge workspace",$"You have been invited to join a HookBridge workspace as {request.Role}.\n\nAccept the invitation within 3 days: {url}/accept-invite?token={Uri.EscapeDataString(raw)}",ct);
        return Accepted(new{id=invitation.Id,invitation.Email,invitation.Role,invitation.ExpiresAt});
    }
    [HttpPatch("{userId:guid}/role")] public async Task<IActionResult> ChangeRole(Guid userId,[FromBody]TeamInvitationRequest request,CancellationToken ct)
    {
        if(!User.IsInRole("Admin")&&!User.HasClaim("permission","team:manage")&&!User.HasClaim("permission","workspace:manage"))return Forbid();if(request.Role is not("Admin" or "Developer" or "Viewer"))return BadRequest("Role must be Admin, Developer, or Viewer.");
        var member=await db.Users.SingleOrDefaultAsync(x=>x.TenantId==TenantId&&x.Id==userId,ct);if(member==null)return NotFound();member.Role=request.Role;await db.SaveChangesAsync(ct);return NoContent();
    }
    [HttpDelete("{userId:guid}")] public async Task<IActionResult> Remove(Guid userId,CancellationToken ct)
    {
        if(!User.IsInRole("Admin")&&!User.HasClaim("permission","team:manage")&&!User.HasClaim("permission","workspace:manage"))return Forbid();if(userId==Guid.Parse(User.FindFirstValue("sub")!))return BadRequest("Use account settings to remove your own account.");
        var member=await db.Users.SingleOrDefaultAsync(x=>x.TenantId==TenantId&&x.Id==userId,ct);if(member==null)return NotFound();
        var refresh=await db.RefreshTokens.Where(x=>x.UserId==userId).ToListAsync(ct);var resets=await db.PasswordResetTokens.Where(x=>x.UserId==userId).ToListAsync(ct);db.RefreshTokens.RemoveRange(refresh);db.PasswordResetTokens.RemoveRange(resets);db.Users.Remove(member);await db.SaveChangesAsync(ct);return NoContent();
    }
}

[ApiController,Authorize,Route("api/platform")]
public sealed class PlatformController(AppDbContext db):ControllerBase
{
    private Guid TenantId=>Guid.Parse(User.FindFirstValue("tenantId")!);
    [HttpGet("environments")] public async Task<IActionResult> Environments(CancellationToken ct)=>Ok(await db.TenantEnvironments.AsNoTracking().Where(x=>x.TenantId==TenantId).OrderBy(x=>x.Name).Select(x=>new{id=x.Id,x.Name,x.CreatedAt}).ToListAsync(ct));
    [HttpPost("environments")] public async Task<IActionResult> AddEnvironment(EnvironmentRequest request,CancellationToken ct){var name=request.Name.Trim().ToLowerInvariant();if(name.Length is <2 or >40||!name.All(c=>char.IsLetterOrDigit(c)||c is '-' or '_'))return BadRequest("Use 2-40 letters, numbers, dashes, or underscores.");if(await db.TenantEnvironments.AnyAsync(x=>x.TenantId==TenantId&&x.Name==name,ct))return Conflict("Environment already exists.");var environment=new TenantEnvironment{TenantId=TenantId,Name=name};db.TenantEnvironments.Add(environment);await db.SaveChangesAsync(ct);return Ok(new{id=environment.Id,environment.Name});}
    [HttpDelete("environments/{id:guid}")] public async Task<IActionResult> RemoveEnvironment(Guid id,CancellationToken ct){if(!User.IsInRole("Admin")&&!User.HasClaim("permission","team:manage")&&!User.HasClaim("permission","workspace:manage"))return Forbid();var environment=await db.TenantEnvironments.SingleOrDefaultAsync(x=>x.Id==id&&x.TenantId==TenantId,ct);if(environment==null)return NotFound();if(environment.Name=="production")return BadRequest("The production environment cannot be removed.");var used=await db.Events.AnyAsync(x=>x.TenantId==TenantId&&x.Environment==environment.Name,ct)||await db.WebhookEndpoints.AnyAsync(x=>x.TenantId==TenantId&&x.Environment==environment.Name,ct);if(used)return Conflict("This environment is in use.");db.TenantEnvironments.Remove(environment);await db.SaveChangesAsync(ct);return NoContent();}
    [HttpGet("schemas")] public async Task<IActionResult> Schemas(CancellationToken ct)=>Ok(await db.EventSchemas.AsNoTracking().Where(x=>x.TenantId==TenantId).OrderBy(x=>x.Environment).ThenBy(x=>x.EventType).Select(x=>new{id=x.Id,x.Environment,x.EventType,x.SchemaJson,x.UpdatedAt}).ToListAsync(ct));
    [HttpPost("schemas")] public async Task<IActionResult> UpsertSchema(EventSchemaRequest request,CancellationToken ct){try{using var _=System.Text.Json.JsonDocument.Parse(request.SchemaJson);}catch(System.Text.Json.JsonException){return BadRequest("Schema must be valid JSON.");}var env=request.Environment.Trim().ToLowerInvariant();var schema=await db.EventSchemas.SingleOrDefaultAsync(x=>x.TenantId==TenantId&&x.Environment==env&&x.EventType==request.EventType,ct);if(schema==null){schema=new EventSchema{TenantId=TenantId,Environment=env,EventType=request.EventType.Trim(),SchemaJson=request.SchemaJson};db.EventSchemas.Add(schema);}else{schema.SchemaJson=request.SchemaJson;schema.UpdatedAt=DateTime.UtcNow;}await db.SaveChangesAsync(ct);return Ok(new{id=schema.Id,schema.Environment,schema.EventType,schema.SchemaJson});}
    [HttpDelete("schemas/{id:guid}")] public async Task<IActionResult> DeleteSchema(Guid id,CancellationToken ct){var schema=await db.EventSchemas.SingleOrDefaultAsync(x=>x.Id==id&&x.TenantId==TenantId,ct);if(schema==null)return NotFound();db.EventSchemas.Remove(schema);await db.SaveChangesAsync(ct);return NoContent();}
    [HttpGet("settings")] public async Task<IActionResult> Settings(CancellationToken ct){var t=await db.Tenants.AsNoTracking().SingleAsync(x=>x.Id==TenantId,ct);return Ok(new{t.MaxDeliveryAttempts,retryIntervalsSeconds=t.RetryIntervalsSeconds.Split(',').Select(int.Parse),t.MonthlyEventLimit,statusPageSlug=t.StatusPageSlug});}
    [HttpPut("settings")] public async Task<IActionResult> SaveSettings(TenantSettingsRequest request,CancellationToken ct){if(!User.IsInRole("Admin")&&!User.HasClaim("permission","team:manage")&&!User.HasClaim("permission","workspace:manage"))return Forbid();if(request.MaxDeliveryAttempts is <1 or >20||request.MonthlyEventLimit is <1 or >10000000||request.RetryIntervalsSeconds.Length is <1 or >10||request.RetryIntervalsSeconds.Any(x=>x is <1 or >86400))return BadRequest("Retry and usage values are outside the allowed range.");var tenant=await db.Tenants.SingleAsync(x=>x.Id==TenantId,ct);tenant.MaxDeliveryAttempts=request.MaxDeliveryAttempts;tenant.RetryIntervalsSeconds=string.Join(',',request.RetryIntervalsSeconds);tenant.MonthlyEventLimit=request.MonthlyEventLimit;tenant.MaxEventSizeBytes=Math.Clamp(request.MaxEventSizeBytes,1024,10485760);if(string.IsNullOrWhiteSpace(tenant.StatusPageSlug))tenant.StatusPageSlug=Guid.NewGuid().ToString("N")[..12];await db.SaveChangesAsync(ct);return Ok(new{tenant.MaxDeliveryAttempts,retryIntervalsSeconds=request.RetryIntervalsSeconds,tenant.MonthlyEventLimit,tenant.MaxEventSizeBytes,statusPageSlug=tenant.StatusPageSlug});}
    [HttpGet("usage")] public async Task<IActionResult> Usage(CancellationToken ct){var start=new DateTime(DateTime.UtcNow.Year,DateTime.UtcNow.Month,1,0,0,0,DateTimeKind.Utc);var tenant=await db.Tenants.AsNoTracking().SingleAsync(x=>x.Id==TenantId,ct);var events=await db.Events.AsNoTracking().CountAsync(x=>x.TenantId==TenantId&&x.CreatedAt>=start,ct);var deliveries=await db.Deliveries.AsNoTracking().CountAsync(x=>x.TenantId==TenantId&&x.CreatedAt>=start,ct);return Ok(new{month=start.ToString("yyyy-MM"),events,eventLimit=tenant.MonthlyEventLimit,deliveries,endpoints=await db.WebhookEndpoints.AsNoTracking().CountAsync(x=>x.TenantId==TenantId,ct)});}
    [HttpGet("alerts")] public async Task<IActionResult> Alerts(CancellationToken ct)=>Ok(await db.AlertSubscriptions.AsNoTracking().Where(x=>x.TenantId==TenantId).OrderByDescending(x=>x.CreatedAt).Select(x=>new{id=x.Id,x.Channel,x.Destination,x.IsActive,x.CreatedAt}).ToListAsync(ct));
    [HttpPost("alerts")] public async Task<IActionResult> AddAlert(AlertSubscriptionRequest request,CancellationToken ct){if(request.Channel is not("Email" or "Webhook"))return BadRequest("Channel must be Email or Webhook.");if(request.Channel=="Email"&&!System.Net.Mail.MailAddress.TryCreate(request.Destination,out _))return BadRequest("Enter a valid email address.");if(request.Channel=="Webhook"&&(!Uri.TryCreate(request.Destination,UriKind.Absolute,out var uri)||uri.Scheme!="https"))return BadRequest("Alert webhook must use HTTPS.");var alert=new AlertSubscription{TenantId=TenantId,Channel=request.Channel,Destination=request.Destination.Trim()};db.AlertSubscriptions.Add(alert);await db.SaveChangesAsync(ct);return Ok(new{id=alert.Id,alert.Channel,alert.Destination,alert.IsActive});}
    [HttpDelete("alerts/{id:guid}")] public async Task<IActionResult> DeleteAlert(Guid id,CancellationToken ct){var alert=await db.AlertSubscriptions.SingleOrDefaultAsync(x=>x.Id==id&&x.TenantId==TenantId,ct);if(alert==null)return NotFound();db.AlertSubscriptions.Remove(alert);await db.SaveChangesAsync(ct);return NoContent();}
    [HttpGet("audit")] public async Task<IActionResult> Audit([FromQuery]int page=1,[FromQuery]int pageSize=50,CancellationToken ct=default){page=Math.Max(1,page);pageSize=Math.Clamp(pageSize,1,200);return Ok(await db.AuditLogs.AsNoTracking().Where(x=>x.TenantId==TenantId).OrderByDescending(x=>x.CreatedAt).Skip((page-1)*pageSize).Take(pageSize).Select(x=>new{id=x.Id,x.UserId,x.Action,x.Resource,x.StatusCode,x.CreatedAt}).ToListAsync(ct));}
}

[ApiController,Route("api/public/status")]
public sealed class PublicStatusController(AppDbContext db):ControllerBase
{
    [HttpGet("{slug}")] public async Task<IActionResult> Get(string slug,CancellationToken ct){var tenant=await db.Tenants.AsNoTracking().SingleOrDefaultAsync(x=>x.StatusPageSlug==slug,ct);if(tenant==null)return NotFound();var endpoints=await db.WebhookEndpoints.AsNoTracking().Where(x=>x.TenantId==tenant.Id&&x.IsActive).Select(x=>new{name=x.Name,lastCheckedAt=x.LastHealthCheckedAt,statusCode=x.LastHealthStatusCode}).ToListAsync(ct);var healthy=endpoints.All(x=>x.statusCode is >=200 and <500);return Ok(new{workspace=tenant.Name,status=healthy?"Operational":"Degraded",checkedAt=DateTime.UtcNow,endpoints});}
}

[ApiController,Authorize,Route("api/deliveries")]
public sealed class DeliveryOperationsController(AppDbContext db):ControllerBase
{
    private Guid TenantId=>Guid.Parse(User.FindFirstValue("tenantId")!);
    [HttpPost("replay")]
    public async Task<IActionResult> ReplayMany(BulkReplayRequest request,CancellationToken ct)
    {
        if(request.DeliveryIds.Length is <1 or >100)return BadRequest("Select between 1 and 100 deliveries.");
        var rows=await db.Deliveries.Where(x=>x.TenantId==TenantId&&request.DeliveryIds.Contains(x.Id)).ToListAsync(ct);
        foreach(var d in rows){d.Status="Pending";d.NextRetryAt=DateTime.UtcNow;d.AttemptCount=0;d.CompletedAt=null;}
        await db.SaveChangesAsync(ct);return Accepted(new{replayed=rows.Count});
    }
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery]string? status,[FromQuery]string? type,[FromQuery]string? search,CancellationToken ct)
    {
        var q=db.Deliveries.AsNoTracking().Where(x=>x.TenantId==TenantId);
        if(!string.IsNullOrWhiteSpace(status)&&status!="All")q=q.Where(x=>x.Status==status);
        if(!string.IsNullOrWhiteSpace(type))q=q.Where(x=>x.Event!.Type.Contains(type));
        if(!string.IsNullOrWhiteSpace(search))q=q.Where(x=>x.Event!.Type.Contains(search)||x.Endpoint!.Name.Contains(search)||x.Id.ToString().Contains(search));
        var rows=await q.OrderByDescending(x=>x.CreatedAt).Take(10000).Select(x=>new{x.Id,x.Status,x.AttemptCount,x.HttpStatusCode,x.LatencyMs,x.CreatedAt,EventType=x.Event!.Type,Endpoint=x.Endpoint!.Name}).ToListAsync(ct);
        static string Csv(object? value)=>"\""+(value?.ToString()?.Replace("\"","\"\"")??"")+"\"";
        var output=new System.Text.StringBuilder("id,status,attempts,httpStatus,latencyMs,createdAt,eventType,endpoint\r\n");
        foreach(var x in rows)output.AppendLine(string.Join(',',new object?[]{x.Id,x.Status,x.AttemptCount,x.HttpStatusCode,x.LatencyMs,x.CreatedAt.ToString("O"),x.EventType,x.Endpoint}.Select(Csv)));
        return File(System.Text.Encoding.UTF8.GetBytes(output.ToString()),"text/csv","hookbridge-deliveries.csv");
    }
}
