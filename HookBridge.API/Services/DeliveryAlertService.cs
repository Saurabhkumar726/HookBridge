using System.Text.Json;
using HookBridge.API.Data;
using Microsoft.EntityFrameworkCore;

namespace HookBridge.API.Services;

public interface IDeliveryAlertService
{
    Task NotifyAsync(Guid tenantId,string subject,string body,CancellationToken cancellationToken);
}

public sealed class DeliveryAlertService(AppDbContext db,IHttpClientFactory clients,IPasswordResetEmailSender email,ILogger<DeliveryAlertService> logger):IDeliveryAlertService
{
    public async Task NotifyAsync(Guid tenantId,string subject,string body,CancellationToken cancellationToken)
    {
        var subscriptions=await db.AlertSubscriptions.AsNoTracking().Where(x=>x.TenantId==tenantId&&x.IsActive).ToListAsync(cancellationToken);
        foreach(var subscription in subscriptions)
        {
            try
            {
                if(subscription.Channel.Equals("Email",StringComparison.OrdinalIgnoreCase)) await email.SendNoticeAsync(subscription.Destination,subject,body,cancellationToken);
                else if(subscription.Channel.Equals("Webhook",StringComparison.OrdinalIgnoreCase)) await clients.CreateClient("webhooks").PostAsJsonAsync(subscription.Destination,new{subject,message=body,tenantId},cancellationToken);
            }
            catch(Exception ex) when(ex is not OperationCanceledException){logger.LogWarning(ex,"Could not send delivery alert to subscription {SubscriptionId}",subscription.Id);}
        }
    }
}

public static class PayloadTransformer
{
    public static string ApplyRules(string json,string rulesJson)
    {
        if(string.IsNullOrWhiteSpace(rulesJson)||rulesJson=="[]")return json;
        var root=System.Text.Json.Nodes.JsonNode.Parse(json);if(root is null)return json;
        var rules=System.Text.Json.JsonSerializer.Deserialize<TransformRule[]>(rulesJson)??[];
        foreach(var rule in rules)
        {
            var operation=rule.Operation.ToLowerInvariant();
            if(operation=="rename")
            {
                var value=Take(root,rule.From);if(value is not null)Set(root,rule.To,value);
            }
            else if(operation=="remove")Remove(root,rule.Path);
            else if(operation=="set")Set(root,rule.Path,rule.Value?.DeepClone());
        }
        return root.ToJsonString();
    }

    public static string Redact(string json,string fields)
    {
        if(string.IsNullOrWhiteSpace(fields)) return json;
        var root=System.Text.Json.Nodes.JsonNode.Parse(json);
        if(root is null)return json;
        foreach(var path in fields.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var segments=path.Split('.',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            System.Text.Json.Nodes.JsonNode? current=root;
            for(var i=0;i<segments.Length-1&&current!=null;i++)current=current[segments[i]];
            if(current is System.Text.Json.Nodes.JsonObject obj&&segments.Length>0&&obj.ContainsKey(segments[^1]))obj[segments[^1]]="[REDACTED]";
        }
        return root.ToJsonString();
    }

    private static System.Text.Json.Nodes.JsonNode? Take(System.Text.Json.Nodes.JsonNode root,string path)
    {
        var (parent,key)=Parent(root,path);if(parent is not System.Text.Json.Nodes.JsonObject obj||!obj.TryGetPropertyValue(key,out var value))return null;return value?.DeepClone();
    }
    private static void Set(System.Text.Json.Nodes.JsonNode root,string path,System.Text.Json.Nodes.JsonNode? value)
    {
        var (parent,key)=Parent(root,path);if(parent is System.Text.Json.Nodes.JsonObject obj)obj[key]=value;
    }
    private static void Remove(System.Text.Json.Nodes.JsonNode root,string path)
    {
        var (parent,key)=Parent(root,path);if(parent is System.Text.Json.Nodes.JsonObject obj)obj.Remove(key);
    }
    private static (System.Text.Json.Nodes.JsonNode? Parent,string Key) Parent(System.Text.Json.Nodes.JsonNode root,string path)
    {
        var parts=path.Split('.',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);if(parts.Length==0)return(null,string.Empty);System.Text.Json.Nodes.JsonNode? current=root;for(var i=0;i<parts.Length-1&&current!=null;i++)current=current[parts[i]];return(current,parts[^1]);
    }
}
public sealed record TransformRule(string Operation,string Path,string From,string To,System.Text.Json.Nodes.JsonNode? Value);
