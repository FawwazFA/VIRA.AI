// MessageDispatcher.cs – handles inbound messages, filtering, priority & batching
using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using VIRA.Mobile.SharedServices;
using VIRA.Server.Hubs;
using Microsoft.Extensions.Logging;

namespace VIRA.Server.Services;

/// <summary>
/// Central dispatcher used by <see cref="ViraHub"/>. It receives raw JSON strings,
/// passes them through <see cref="ResponseFilterService"/> (optional), puts them
/// into a priority channel and a background batch‑sender pushes them to all
/// connected clients.
/// </summary>
public class MessageDispatcher : IHostedService, IDisposable
{
    private readonly IHubContext<ViraHub> _hubContext;
    private readonly ILogger<MessageDispatcher> _logger;
    private readonly ResponseFilterService _filter;
    private readonly Channel<string> _highPri;
    private readonly Channel<string> _normal;
    private CancellationTokenSource? _cts;
    private Task _backgroundTask = Task.CompletedTask;

    public MessageDispatcher(IHubContext<ViraHub> hubContext,
                             ResponseFilterService filter,
                             ILogger<MessageDispatcher> logger)
    {
        _hubContext = hubContext;
        _filter = filter;
        _logger = logger;
        // unbounded channels – back‑pressure is handled by batcher delay
        _highPri = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
        _normal = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    }

    /// <summary>
    /// Called by the Hub to enqueue a message.
    /// </summary>
    /// <param name="jsonMessage">Raw JSON payload from client.</param>
    /// <param name="highPriority">If true the message jumps ahead of the queue.</param>
    public void EnqueueMessage(string jsonMessage, bool highPriority = false)
    {
        // Filter first – if empty after filter we drop it silently.
        var filtered = _filter.Filter(jsonMessage);
        if (string.IsNullOrEmpty(filtered))
        {
            _logger.LogDebug("Message dropped by filter");
            return;
        }

        var target = highPriority ? _highPri.Writer : _normal.Writer;
        target.TryWrite(filtered);
    }

    // IHostedService implementation – start background batch sender
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _backgroundTask = Task.Run(ProcessQueueAsync);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        try { await _backgroundTask; }
        catch (OperationCanceledException) { /* normal shutdown */ }
    }

    private async Task ProcessQueueAsync()
    {
        var token = _cts!.Token;
        var batch = new List<string>(capacity: 20);
        var batchDelay = TimeSpan.FromMilliseconds(100); // 0.1 s batch window
        try
        {
            while (!token.IsCancellationRequested)
            {
                // Wait until EITHER queue has data (previously blocked on high-pri only,
                // starving normal messages until a high-pri one arrived).
                var waitHigh = _highPri.Reader.WaitToReadAsync(token).AsTask();
                var waitNormal = _normal.Reader.WaitToReadAsync(token).AsTask();
                await Task.WhenAny(waitHigh, waitNormal);
                token.ThrowIfCancellationRequested();

                // Collect a little more within the batch window
                await Task.Delay(batchDelay, token);

                // Drain high priority first, then normal, up to 20 per batch
                while (batch.Count < 20 && _highPri.Reader.TryRead(out var hi)) batch.Add(hi);
                while (batch.Count < 20 && _normal.Reader.TryRead(out var lo)) batch.Add(lo);

                if (batch.Count == 0) continue;

                try
                {
                    var payload = System.Text.Json.JsonSerializer.Serialize(batch);
                    await _hubContext.Clients.All.SendAsync("ReceiveBatch", payload, token);
                    _logger.LogInformation("Dispatched batch of {Count} messages", batch.Count);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error sending batch to clients");
                }
                finally
                {
                    batch.Clear();
                }
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    public void Dispose()
    {
        _cts?.Dispose();
    }
}
