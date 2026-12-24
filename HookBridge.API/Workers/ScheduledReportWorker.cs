using HookBridge.API.Data;
using HookBridge.API.Services;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Workers;

public sealed class ScheduledReportWorker(IServiceScopeFactory scopes,ILogger<ScheduledReportWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();var email=scope.ServiceProvider.GetRequiredService<IPasswordResetEmailSender>();
                var due=await db.ScheduledReports.Where(x=>x.IsActive&&x.NextRunAt<=DateTime.UtcNow).OrderBy(x=>x.NextRunAt).Take(20).ToListAsync(stoppingToken);
                foreach(var report in due)
                {
                    var from=report.Frequency=="Monthly"?DateTime.UtcNow.AddMonths(-1):DateTime.UtcNow.AddDays(-7);
                    var events=await db.Events.AsNoTracking().CountAsync(x=>x.TenantId==report.TenantId&&x.CreatedAt>=from,stoppingToken);
                    var deliveries=await db.Deliveries.AsNoTracking().Where(x=>x.TenantId==report.TenantId&&x.CreatedAt>=from).GroupBy(x=>x.Status).Select(g=>new{g.Key,Count=g.Count()}).ToListAsync(stoppingToken);
                    await email.SendNoticeAsync(report.Destination,$"HookBridge {report.Frequency.ToLowerInvariant()} report",$"Events: {events}\nDelivery outcomes: {string.Join(", ",deliveries.Select(x=>$"{x.Key}: {x.Count}"))}\nPeriod start (UTC): {from:O}",stoppingToken);
                    report.NextRunAt=report.Frequency=="Monthly"?DateTime.UtcNow.AddMonths(1):DateTime.UtcNow.AddDays(7);
                }
                if(due.Count>0)await db.SaveChangesAsync(stoppingToken);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex){logger.LogError(ex,"Scheduled report processing failed");}
            await Task.Delay(TimeSpan.FromMinutes(1),stoppingToken);
        }
    }
}


