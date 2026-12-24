using System.Diagnostics;
using System.Text;
using HookBridge.API.Data;
using HookBridge.API.Entities;
using HookBridge.API.Hubs;
using HookBridge.API.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Workers;

public sealed class WebhookDeliveryWorker(IServiceScopeFactory scopes,IHttpClientFactory clients,IHubContext<DeliveryHub> hub,ILogger<WebhookDeliveryWorker> logger,IConfiguration configuration):BackgroundService
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid,DateTime> AlertCooldowns=new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid,System.Threading.SemaphoreSlim> EndpointSemaphores=new();
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var pollScope=scopes.CreateAsyncScope();var pollDb=pollScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now=DateTime.UtcNow;
                var batch=await pollDb.Deliveries.AsNoTracking().Where(x=>((x.Status=="Pending"||x.Status=="Retrying")&&x.NextRetryAt<=now||(x.Status=="Processing"&&x.LeaseExpiresAt<now))&&x.Endpoint!.IsActive&&(!x.Endpoint.PreserveOrder||!pollDb.Deliveries.Any(previous=>previous.EndpointId==x.EndpointId&&previous.Id!=x.Id&&(previous.Status=="Pending"||previous.Status=="Retrying"||previous.Status=="Processing")&&previous.Event!.CreatedAt<x.Event!.CreatedAt)))
                    .OrderBy(x=>x.NextRetryAt).Take(100).Select(x=>new{ x.Id,x.EndpointId,Limit=x.Endpoint!.MaxConcurrentDeliveries,PauseStart=x.Endpoint.PauseStartUtc,PauseEnd=x.Endpoint.PauseEndUtc}).ToListAsync(stoppingToken);
                await Parallel.ForEachAsync(batch,new ParallelOptions{MaxDegreeOfParallelism=20,CancellationToken=stoppingToken},async(candidate,ct)=>
                {
                    var semaphore=EndpointSemaphores.GetOrAdd(candidate.EndpointId,_=>new System.Threading.SemaphoreSlim(Math.Clamp(candidate.Limit,1,20)));
                    await semaphore.WaitAsync(ct);
                    try
                    {
                        if(candidate.PauseStart is DateTime start&&candidate.PauseEnd is DateTime end&&IsInPauseWindow(start,end,DateTime.UtcNow))return;
                        await using var deliveryScope=scopes.CreateAsyncScope();var db=deliveryScope.ServiceProvider.GetRequiredService<AppDbContext>();var claimTime=DateTime.UtcNow;
                        var claimed=await db.Deliveries.Where(x=>x.Id==candidate.Id&&((x.Status=="Pending"||x.Status=="Retrying")&&x.NextRetryAt<=claimTime||(x.Status=="Processing"&&x.LeaseExpiresAt<claimTime))).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Processing").SetProperty(x=>x.LeaseExpiresAt,claimTime.AddMinutes(2)),ct);
                        if(claimed==0)return;
                        var delivery=await db.Deliveries.Include(x=>x.Event).Include(x=>x.Endpoint).SingleAsync(x=>x.Id==candidate.Id,ct);
                        await DeliverAsync(deliveryScope.ServiceProvider,db,delivery,ct);
                    }
                    finally{semaphore.Release();}
                });
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex){logger.LogError(ex,"Delivery polling failed");}
            await Task.Delay(TimeSpan.FromSeconds(2),stoppingToken);
        }
    }

    private async Task DeliverAsync(IServiceProvider services,AppDbContext db,WebhookDelivery delivery,CancellationToken ct)
    {
        var endpoint=delivery.Endpoint!;
        var tenant=await db.Tenants.AsNoTracking().SingleAsync(x=>x.Id==delivery.TenantId,ct);
        var timer=Stopwatch.StartNew();
        delivery.AttemptCount++;
        delivery.ResponseBody=null;
        var sentPayload=string.Empty;
        var sentHeaders=string.Empty;
        try
        {
            if(!await OutboundUrlValidator.IsSafeAsync(endpoint.Url,configuration.GetValue<bool>("Webhook:AllowPrivateAddresses"),ct))throw new HttpRequestException("Webhook target resolves to a private or reserved address.");
            var payload=PayloadTransformer.ApplyRules(delivery.Event!.PayloadJson,endpoint.TransformRulesJson);
            payload=PayloadTransformer.Redact(payload,endpoint.RedactedFields);
            sentPayload=payload;
            var signature=new HmacSignerService().Sign(payload,endpoint.SigningSecret);
            using var request=new HttpRequestMessage(HttpMethod.Post,endpoint.Url){Content=new StringContent(payload,Encoding.UTF8,"application/json")};
            request.Headers.Add("X-HookBridge-Signature",signature);
            request.Headers.Add("X-HookBridge-Event",delivery.Event.Type);
            request.Headers.Add("X-HookBridge-Delivery",delivery.Id.ToString());
            request.Headers.Add("X-HookBridge-Environment",delivery.Event.Environment);
            sentHeaders=System.Text.Json.JsonSerializer.Serialize(new Dictionary<string,string>{{"Content-Type","application/json"},{"X-HookBridge-Signature",signature},{"X-HookBridge-Event",delivery.Event.Type},{"X-HookBridge-Delivery",delivery.Id.ToString()},{"X-HookBridge-Environment",delivery.Event.Environment}});
            using var response=await SendRequestAsync(endpoint,request,ct);
            delivery.HttpStatusCode=(int)response.StatusCode;
            var body=await response.Content.ReadAsStringAsync(ct);
            delivery.ResponseBody=body[..Math.Min(2000,body.Length)];
            delivery.ResponseHeaders=System.Text.Json.JsonSerializer.Serialize(response.Headers.ToDictionary(x=>x.Key,x=>string.Join(",",x.Value)));
            var accepted=IsAcceptedStatus(endpoint.AcceptedStatusCodes,(int)response.StatusCode);
            delivery.Status=accepted?"Delivered":delivery.AttemptCount>=tenant.MaxDeliveryAttempts?"DeadLetter":"Retrying";
        }
        catch(Exception ex) when(ex is not OperationCanceledException)
        {
            delivery.ResponseBody=ex.Message[..Math.Min(2000,ex.Message.Length)];
            delivery.Status=delivery.AttemptCount>=tenant.MaxDeliveryAttempts?"DeadLetter":"Retrying";
        }
        timer.Stop();
        delivery.LatencyMs=(int)timer.ElapsedMilliseconds;
        delivery.LeaseExpiresAt=null;
        db.DeliveryAttempts.Add(new DeliveryAttempt{TenantId=delivery.TenantId,DeliveryId=delivery.Id,AttemptNumber=delivery.AttemptCount,HttpStatusCode=delivery.HttpStatusCode,LatencyMs=delivery.LatencyMs,RequestBody=sentPayload,RequestHeaders=sentHeaders,ResponseBody=delivery.ResponseBody,ResponseHeaders=delivery.ResponseHeaders,Error=delivery.HttpStatusCode is null?delivery.ResponseBody??"":string.Empty});
        endpoint.LastHealthCheckedAt=DateTime.UtcNow;
        endpoint.LastHealthStatusCode=delivery.HttpStatusCode;
        if(delivery.Status=="Delivered")endpoint.ConsecutiveFailures=0;
        else
        {
            endpoint.ConsecutiveFailures++;
            if(endpoint.ConsecutiveFailures>=endpoint.AutoPauseFailureThreshold)endpoint.IsActive=false;
        }
        var paused=!endpoint.IsActive&&delivery.Status!="Delivered";
        if(paused||delivery.Status=="DeadLetter")
        {
            var hasOpenIncident=await db.IncidentTimelineEntries.AnyAsync(x=>x.TenantId==delivery.TenantId&&x.EndpointId==endpoint.Id&&x.Status=="Open",ct);
            if(!hasOpenIncident)db.IncidentTimelineEntries.Add(new IncidentTimelineEntry{TenantId=delivery.TenantId,EndpointId=endpoint.Id,Title=paused?$"Endpoint paused: {endpoint.Name}":$"Dead letter delivery: {endpoint.Name}",Details=$"Delivery {delivery.Id} for event {delivery.Event!.Type} ended in {delivery.Status} after {delivery.AttemptCount} attempts."});
        }
        if(delivery.Status is "Delivered" or "DeadLetter")delivery.CompletedAt=DateTime.UtcNow;
        else
        {
            var configured=string.IsNullOrWhiteSpace(endpoint.RetryIntervalsSeconds)?tenant.RetryIntervalsSeconds:endpoint.RetryIntervalsSeconds;
            var retrySeconds=configured.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(x=>int.TryParse(x,out var n)?Math.Clamp(n,1,86400):30).ToArray();
            var delay=retrySeconds.Length==0?30:retrySeconds[Math.Min(delivery.AttemptCount-1,retrySeconds.Length-1)];
            delivery.NextRetryAt=DateTime.UtcNow.AddSeconds(delay);
        }
        await db.SaveChangesAsync(ct);
        await hub.Clients.Group($"tenant:{delivery.TenantId}").SendAsync("deliveryUpdated",new{id=delivery.Id,status=delivery.Status,httpStatusCode=delivery.HttpStatusCode,latencyMs=delivery.LatencyMs},ct);
        if(paused||delivery.Status=="DeadLetter")
        {
            var alerts=services.GetRequiredService<IDeliveryAlertService>();
            var subject=paused?"HookBridge paused a failing endpoint":"A webhook delivery reached the dead letter queue";
            await alerts.NotifyAsync(delivery.TenantId,subject,$"Endpoint: {endpoint.Name}\nEvent: {delivery.Event!.Type}\nDelivery: {delivery.Id}\nStatus: {delivery.Status}\nAttempts: {delivery.AttemptCount}",ct);
        }
        await EvaluateAlertRulesAsync(services,db,delivery.TenantId,ct);
    }

    private async Task<HttpResponseMessage> SendRequestAsync(WebhookEndpoint endpoint,HttpRequestMessage request,CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(endpoint.ClientCertificatePath))return await clients.CreateClient("webhooks").SendAsync(request,ct);
        var certificateId=endpoint.ClientCertificatePath;
        var certificatePath=configuration[$"WebhookCertificates:{certificateId}:Path"];
        if(string.IsNullOrWhiteSpace(certificatePath))throw new InvalidOperationException("The configured client certificate identifier is not available.");
        var password=configuration[$"WebhookCertificates:{certificateId}:Password"];
        var certificate=new System.Security.Cryptography.X509Certificates.X509Certificate2(certificatePath,password,System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.EphemeralKeySet);
        var handler=OutboundUrlValidator.CreateHandler(configuration.GetValue<bool>("Webhook:AllowPrivateAddresses"));handler.SslOptions.ClientCertificates=new System.Security.Cryptography.X509Certificates.X509CertificateCollection{certificate};
        var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(5)};
        try{return await client.SendAsync(request,ct);}finally{client.Dispose();certificate.Dispose();}
    }
    private static async Task EvaluateAlertRulesAsync(IServiceProvider services,AppDbContext db,Guid tenantId,CancellationToken ct)
    {
        var rules=await db.OperationalAlertRules.AsNoTracking().Where(x=>x.TenantId==tenantId&&x.IsActive).ToListAsync(ct);
        if(rules.Count==0)return;
        var since=DateTime.UtcNow.AddMinutes(-15);
        var recent=await db.Deliveries.AsNoTracking().Where(x=>x.TenantId==tenantId&&x.CreatedAt>=since).Select(x=>new{x.Status,x.LatencyMs}).ToListAsync(ct);
        foreach(var rule in rules)
        {
            double value=rule.Metric switch{"failure-rate"=>recent.Count==0?0d:100d*recent.Count(x=>x.Status=="DeadLetter")/recent.Count,"average-latency-ms"=>recent.Where(x=>x.LatencyMs!=null).Select(x=>(double)x.LatencyMs!.Value).DefaultIfEmpty().Average(),"pending-deliveries"=>(double)await db.Deliveries.AsNoTracking().CountAsync(x=>x.TenantId==tenantId&&(x.Status=="Pending"||x.Status=="Retrying"),ct),_=>0d};
            if((decimal)value<rule.Threshold)continue;
            var last=AlertCooldowns.GetValueOrDefault(rule.Id,DateTime.MinValue);
            if(DateTime.UtcNow-last<TimeSpan.FromMinutes(5))continue;
            AlertCooldowns[rule.Id]=DateTime.UtcNow;
            await services.GetRequiredService<IDeliveryAlertService>().NotifyAsync(tenantId,$"HookBridge alert: {rule.Metric}",$"Metric {rule.Metric} is {value:0.##}, above the configured threshold {rule.Threshold:0.##}.",ct);
        }
    }

    private static bool IsInPauseWindow(DateTime? start,DateTime? end,DateTime utc)
    {
        if(start is not DateTime startTime||end is not DateTime endTime)return false;
        var from=startTime.TimeOfDay;var until=endTime.TimeOfDay;var time=utc.TimeOfDay;
        return from<=until?time>=from&&time<until:time>=from||time<until;
    }

    private static bool IsAcceptedStatus(string rules,int status)
    {
        foreach(var rule in rules.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var parts=rule.Split('-',StringSplitOptions.TrimEntries);
            if(parts.Length==1&&int.TryParse(parts[0],out var exact)&&status==exact)return true;
            if(parts.Length==2&&int.TryParse(parts[0],out var low)&&int.TryParse(parts[1],out var high)&&status>=low&&status<=high)return true;
        }
        return false;
    }
}





