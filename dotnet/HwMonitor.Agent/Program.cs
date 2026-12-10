using HwMonitor.Agent;

var builder = Host.CreateApplicationBuilder(args);

var baseUrl = builder.Configuration["ApiSettings:BaseUrl"]
    ?? throw new InvalidOperationException("ApiSettings:BaseUrl is missing.");
var agentKey = builder.Configuration["ApiSettings:AgentKey"]
    ?? throw new InvalidOperationException("ApiSettings:AgentKey is missing.");

builder.Services.AddHttpClient("TelemetryApi", client =>
{
    client.BaseAddress = new Uri(baseUrl);
    client.DefaultRequestHeaders.Add("X-Agent-Key", agentKey);
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();