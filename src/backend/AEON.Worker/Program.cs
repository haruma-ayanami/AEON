using AEON.Infrastructure;
using AEON.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
var connection = builder.Configuration.GetConnectionString("Aeon")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Aeon.");
builder.Services.AddDbContext<AeonDb>(options => options.UseNpgsql(connection).UseSnakeCaseNamingConvention());
if (builder.Configuration.GetValue("NativeChains:Only", false))
{
    builder.Services.AddNativeWatchers(builder.Configuration);
    builder.Services.AddHostedService<LocalStopService>();
    await builder.Build().RunAsync();
    return;
}
var networkCode = builder.Configuration["Ethereum:NetworkCode"] ?? "ETH_SEPOLIA";
var rpcUrl = builder.Configuration[$"Evm:RpcUrls:{networkCode}"] ?? builder.Configuration["Ethereum:RpcUrl"];
if (!Uri.TryCreate(rpcUrl, UriKind.Absolute, out var endpoint) ||
    (endpoint.Scheme != "https" && !(endpoint.Scheme == "http" && endpoint.IsLoopback)))
    throw new InvalidOperationException("Set the selected network RPC URL to an HTTPS EVM endpoint or localhost.");

builder.Services.AddSingleton(_ => new HttpClient(new SocketsHttpHandler
{
    AllowAutoRedirect = false,
    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
})
{
    BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 32 * 1024 * 1024
});
builder.Services.AddSingleton<SepoliaRpc>();
builder.Services.AddScoped<BlockScanner>();
builder.Services.AddHostedService<ScannerWorker>();
builder.Services.AddHostedService<LocalStopService>();
await builder.Build().RunAsync();
