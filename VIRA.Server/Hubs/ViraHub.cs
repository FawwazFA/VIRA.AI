// ViraHub.cs – SignalR hub for VIRA
using Microsoft.AspNetCore.SignalR;
using VIRA.Server.Services;
using VIRA.Mobile.SharedServices;

namespace VIRA.Server.Hubs;

/// <summary>
/// Hub that receives JSON‑RPC messages from any client (desktop, mobile, wearable).
/// It forwards the raw payload to <see cref="MessageDispatcher"/> which applies
/// filtering, priority handling and batch‑sends to all connected clients.
/// </summary>
public class ViraHub : Hub
{
    private readonly MessageDispatcher _dispatcher;
    private readonly ILogger<ViraHub> _logger;

    public ViraHub(MessageDispatcher dispatcher, ILogger<ViraHub> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <summary>
    /// Clients call this method to send a message to the server.
    /// </summary>
    public async Task ReceiveMessage(string jsonMessage)
    {
        _logger.LogInformation("[ViraHub] Received message from connection {ConnId}", Context.ConnectionId);
        // Forward to dispatcher (default priority = false)
        _dispatcher.EnqueueMessage(jsonMessage, highPriority: false);
        await Task.CompletedTask;
    }
}
