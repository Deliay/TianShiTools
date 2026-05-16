using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TianShiTools.Database;
using TianShiTools.McpServer.Resources;
using TianShiTools.McpServer.Tools;

var builder = Host.CreateApplicationBuilder(args);

// Configure all logs to go to stderr (stdout is used for the MCP protocol messages).
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<HttpClient>(_ => new HttpClient(new EndfieldMessageHandler())
{
    BaseAddress = new Uri("https://endfield-assets.fffdan.com"),
});

// Add the MCP services: the transport to use (stdio) and the tools to register.
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<RandomNumberTools>()
    .WithTools<EndfieldTools>()
    .WithResources<EndfieldSkillResources>();

await builder.Build().RunAsync();