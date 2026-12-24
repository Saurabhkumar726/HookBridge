using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
namespace HookBridge.API.Hubs;
[Authorize] public sealed class DeliveryHub:Hub { public override async Task OnConnectedAsync(){var tenant=Context.User?.FindFirst("tenantId")?.Value;if(Guid.TryParse(tenant,out var id))await Groups.AddToGroupAsync(Context.ConnectionId,$"tenant:{id}");await base.OnConnectedAsync();} }
