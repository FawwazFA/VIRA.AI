using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.SignalR;
using VIRA.Server.Hubs;
using VIRA.Server.Services;
using VIRA.Mobile.SharedServices;

var builder = WebApplication.CreateBuilder(args);

// ── Services ──────────────────────────────────────────────────────────────────
builder.Services.AddOpenApi();
builder.Services.AddSignalR(opts =>
{
    opts.MaximumReceiveMessageSize = 10 * 1024 * 1024; // 10MB for screen frames
    opts.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

// Original services
builder.Services.AddSingleton<ResponseFilterService>();
builder.Services.AddHostedService<MessageDispatcher>();

// VIRA Lite services
builder.Services.AddSingleton<DeviceRegistryService>();
builder.Services.AddSingleton<DroneEcosystemService>();

// CORS – allow VIRA Lite agents and dashboard
// CORS: hanya origin yang didaftarkan (ViraHub:AllowedOrigins). Klien native (app Android/Lite) tidak memakai CORS.
var allowedOrigins = builder.Configuration.GetSection("ViraHub:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(opts =>
{
    opts.AddPolicy("ViraPolicy", p =>
    {
        if (allowedOrigins.Length > 0) p.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        // tanpa daftar → tidak ada origin browser yang diizinkan
    });
});

var app = builder.Build();

// ── Pipeline ──────────────────────────────────────────────────────────────────
if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseCors("ViraPolicy");

// ── Autentikasi pemilik untuk SEMUA endpoint REST /api/* ─────────────────────
// Header: X-Owner-Token (atau Authorization: Bearer <token>). Nilai bawaan CHANGE-ME ditolak.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        var registry = ctx.RequestServices.GetRequiredService<DeviceRegistryService>();
        var token = ctx.Request.Headers["X-Owner-Token"].ToString();
        if (string.IsNullOrEmpty(token))
        {
            var auth = ctx.Request.Headers.Authorization.ToString();
            if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) token = auth[7..].Trim();
        }
        if (!registry.ValidateOwnerToken(token))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await ctx.Response.WriteAsync("Unauthorized");
            return;
        }
    }
    await next();
});
// app.UseHttpsRedirection(); // Disabled for local HTTP / IoT hub on port 5153

// Original VIRA hub (desktop, mobile, wearable)
app.MapHub<ViraHub>("/vira");

// VIRA Lite hub (device agents)
app.MapHub<ViraLiteHub>("/vira-lite");

// REST endpoint: list all connected devices
app.MapGet("/api/devices", (DeviceRegistryService registry) =>
{
    var devices = registry.GetAllDevices().Select(d => new
    {
        d.Profile.DeviceId,
        d.Profile.Alias,
        d.Profile.OS,
        d.Profile.SupportsScreen,
        d.Profile.SupportsShell,
        d.Profile.SupportsInput,
        d.LastSeen,
        IsOnline = registry.IsOnline(d.Profile.DeviceId),
    });
    return Results.Ok(devices);
}).WithName("GetDevices");

// REST endpoint: send command to a specific device (or all devices if deviceId == 'all')
app.MapPost("/api/devices/{deviceId}/command", async (
    string deviceId,
    LiteCommandRequest cmd,
    IHubContext<ViraLiteHub> hubContext) =>
{
    var payload = System.Text.Json.JsonSerializer.Serialize(new
    {
        CommandId = Guid.NewGuid().ToString(),
        cmd.Type,
        cmd.Payload,
        Priority = 0,
    });
    if (deviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || deviceId.Equals("semua", StringComparison.OrdinalIgnoreCase))
    {
        await hubContext.Clients.All.SendAsync("ExecuteCommand", payload);
    }
    else
    {
        await hubContext.Clients.Group($"device:{deviceId}").SendAsync("ExecuteCommand", payload);
    }
    return Results.Ok(new { sent = true, deviceId });
}).WithName("SendCommand");

// REST endpoint: execute any command and wait for device response
app.MapPost("/api/devices/{deviceId}/exec", async (
    string deviceId,
    LiteCommandRequest cmd,
    IHubContext<ViraLiteHub> hubContext) =>
{
    var commandId = Guid.NewGuid().ToString();
    var tcs = new TaskCompletionSource<string>();
    ViraLiteHub.PendingShellExecs[commandId] = tcs;

    var payload = System.Text.Json.JsonSerializer.Serialize(new
    {
        CommandId = commandId,
        cmd.Type,
        cmd.Payload,
        Priority = 0,
    });

    if (deviceId.Equals("all", StringComparison.OrdinalIgnoreCase) || deviceId.Equals("semua", StringComparison.OrdinalIgnoreCase))
    {
        await hubContext.Clients.All.SendAsync("ExecuteCommand", payload);
    }
    else
    {
        await hubContext.Clients.Group($"device:{deviceId}").SendAsync("ExecuteCommand", payload);
    }

    try
    {
        var resultJson = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(25));
        using var doc = System.Text.Json.JsonDocument.Parse(resultJson);
        var success = true;
        var output = "";
        
        if (doc.RootElement.TryGetProperty("Success", out var succElem) || doc.RootElement.TryGetProperty("success", out succElem))
            success = succElem.GetBoolean();
            
        if (doc.RootElement.TryGetProperty("Output", out var outElem) || doc.RootElement.TryGetProperty("output", out outElem))
            output = outElem.GetString() ?? "";
            
        if (string.IsNullOrEmpty(output) && (doc.RootElement.TryGetProperty("Error", out var errElem) || doc.RootElement.TryGetProperty("error", out errElem)))
            output = errElem.GetString() ?? "";

        return Results.Ok(new { success, output });
    }
    catch (TimeoutException)
    {
        ViraLiteHub.PendingShellExecs.TryRemove(commandId, out _);
        return Results.Ok(new { success = false, output = "[TIMEOUT: Device tidak merespons dalam 25 detik]" });
    }
    catch (Exception ex)
    {
        ViraLiteHub.PendingShellExecs.TryRemove(commandId, out _);
        return Results.Ok(new { success = false, output = $"[ERROR: {ex.Message}]" });
    }
}).WithName("ExecuteDeviceCommand");

// REST endpoint: send shell command and wait for output
app.MapPost("/api/devices/{deviceId}/shell-exec", async (
    string deviceId,
    LiteCommandRequest cmd,
    IHubContext<ViraLiteHub> hubContext) =>
{
    var commandId = Guid.NewGuid().ToString();
    var tcs = new TaskCompletionSource<string>();
    ViraLiteHub.PendingShellExecs[commandId] = tcs;

    var payload = System.Text.Json.JsonSerializer.Serialize(new
    {
        CommandId = commandId,
        Type = "shell",
        cmd.Payload,
        Priority = 0,
    });

    await hubContext.Clients.Group($"device:{deviceId}").SendAsync("ExecuteCommand", payload);

    try
    {
        // 30s timeout
        var resultJson = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
        using var doc = System.Text.Json.JsonDocument.Parse(resultJson);
        var success = true;
        var output = "";
        
        if (doc.RootElement.TryGetProperty("Success", out var succElem) || doc.RootElement.TryGetProperty("success", out succElem))
            success = succElem.GetBoolean();
            
        if (doc.RootElement.TryGetProperty("Output", out var outElem) || doc.RootElement.TryGetProperty("output", out outElem))
            output = outElem.GetString() ?? "";
            
        if (string.IsNullOrEmpty(output) && (doc.RootElement.TryGetProperty("Error", out var errElem) || doc.RootElement.TryGetProperty("error", out errElem)))
            output = errElem.GetString() ?? "";

        return Results.Ok(new { success, output });
    }
    catch (TimeoutException)
    {
        ViraLiteHub.PendingShellExecs.TryRemove(commandId, out _);
        return Results.Ok(new { success = false, output = "[TIMEOUT: no response from device in 30s]" });
    }
    catch (Exception ex)
    {
        ViraLiteHub.PendingShellExecs.TryRemove(commandId, out _);
        return Results.Ok(new { success = false, output = $"[ERROR: {ex.Message}]" });
    }
}).WithName("ShellExec");

// ── Ecosystem: Eagle GCS & Moonharvest Control Endpoints ────────────────────
app.MapGet("/api/ecosystem/eagle/status", async (DroneEcosystemService drone) =>
{
    var status = await drone.GetEagleStatusAsync();
    return Results.Ok(status);
}).WithName("GetEagleStatus");

app.MapPost("/api/ecosystem/eagle/start", async (DroneEcosystemService drone) =>
{
    var status = await drone.StartEagleGcsAsync();
    return Results.Ok(status);
}).WithName("StartEagleGcs");

app.MapPost("/api/ecosystem/eagle/stop", async (DroneEcosystemService drone) =>
{
    var ok = await drone.StopEagleGcsAsync();
    return Results.Ok(new { success = ok });
}).WithName("StopEagleGcs");

app.MapGet("/api/ecosystem/moonharvest/status", async (DroneEcosystemService drone) =>
{
    var status = await drone.GetMoonharvestStatusAsync();
    return Results.Ok(status);
}).WithName("GetMoonharvestStatus");

app.MapPost("/api/ecosystem/moonharvest/start", async (DroneEcosystemService drone) =>
{
    var status = await drone.StartMoonharvestDemoAsync();
    return Results.Ok(status);
}).WithName("StartMoonharvest");

app.MapPost("/api/ecosystem/moonharvest/stop", async (DroneEcosystemService drone) =>
{
    var ok = await drone.StopMoonharvestAsync();
    return Results.Ok(new { success = ok });
}).WithName("StopMoonharvest");

app.Run();

record LiteCommandRequest(string Type, string Payload);
record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
