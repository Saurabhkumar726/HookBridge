using HookBridge.API.Data;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Workers;

public sealed class RetentionWorker(IServiceScopeFactory scopes,ILogger<RetentionWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var policies=await db.Tenants.AsNoTracking().OrderBy(x=>x.Id).Select(x=>new{x.Id,x.EventRetentionDays}).ToListAsync(stoppingToken);
                foreach(var policy in policies)
                {
                    var cutoff=DateTime.UtcNow.AddDays(-Math.Clamp(policy.EventRetentionDays,1,3650));
                    var deliveryIds=db.Deliveries.Where(x=>x.TenantId==policy.Id&&x.Event!.CreatedAt<cutoff).Select(x=>x.Id);
                    await db.DeliveryAnnotations.Where(x=>x.TenantId==policy.Id&&deliveryIds.Contains(x.DeliveryId)).ExecuteDeleteAsync(stoppingToken);
                    await db.DeliveryAttempts.Where(x=>x.TenantId==policy.Id&&deliveryIds.Contains(x.DeliveryId)).ExecuteDeleteAsync(stoppingToken);
                    await db.Deliveries.Where(x=>x.TenantId==policy.Id&&x.Event!.CreatedAt<cutoff).ExecuteDeleteAsync(stoppingToken);
                    await db.Events.Where(x=>x.TenantId==policy.Id&&x.CreatedAt<cutoff).ExecuteDeleteAsync(stoppingToken);
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex){logger.LogError(ex,"Event retention cleanup failed");}
            await Task.Delay(TimeSpan.FromHours(12),stoppingToken);
        }
    }
}

