using Azure.Core;
using Azure.Identity;
using MemoApp.Config;
using MemoApp.Memos;
using MemoApp.Security;
using MemoApp.Ui;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// The "Testing" environment replaces external dependencies (Azure, Entra ID) with fakes.
var isTesting = builder.Environment.IsEnvironment("Testing");

if (!isTesting)
{
    // Added last so App Configuration values take precedence over other sources.
    ((IConfigurationBuilder)builder.Configuration).Add(new AzureAppConfigSource());
}

var services = builder.Services;
services.AddAuthorization();
services.AddValidatedOptions<UploadOptions>(UploadOptions.Section);

if (!isTesting)
{
    services.AddEntraAuthentication();
    services.AddValidatedOptions<KeyVaultOptions>(KeyVaultOptions.Section);
    services.AddValidatedOptions<CosmosOptions>(CosmosOptions.Section);
    services.AddValidatedOptions<StorageOptions>(StorageOptions.Section);
    services.AddSingleton<TokenCredential, DefaultAzureCredential>();
    services.AddSingleton<Database>();
    services.AddSingleton<IMemoRepository, CosmosMemoRepository>();
    services.AddSingleton<IBackgroundStore, BlobBackgroundStore>();
}

var maxUploadBytes = builder.Configuration.GetSection(UploadOptions.Section).Get<UploadOptions>()?.MaxRequestSizeBytes
    ?? new UploadOptions().MaxRequestSizeBytes;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxUploadBytes);
services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = maxUploadBytes);
services.Configure<ForwardedHeadersOptions>(o =>
{
    // TLS terminates at the Container Apps ingress.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

if (!isTesting)
{
    // Fail fast on startup (options validation runs via ValidateOnStart; clients connect eagerly).
    app.Services.GetRequiredService<IMemoRepository>();
    app.Services.GetRequiredService<IBackgroundStore>();
}

app.UseForwardedHeaders();
app.UseAuthentication();
app.UseProtectedPaths();
// no-cache = always revalidate (ETag), so a rebuilt dashboard is never served from a stale browser cache
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache"
});
app.UseAuthorization();

app.MapGet("/", () => Page(app.Environment, "index.html"));
app.MapGet("/dashboard", () => Page(app.Environment, "dashboard/dashboard.html")).RequireAuthorization();
if (!isTesting) app.MapAuthEndpoints();
app.MapMemoEndpoints();
app.MapBoardEndpoints();
app.MapUiEndpoints();

app.Run();

static IResult Page(IWebHostEnvironment env, string path)
{
    var file = env.WebRootFileProvider.GetFileInfo(path);
    return file.Exists ? Results.Stream(file.CreateReadStream(), "text/html") : Results.NotFound();
}

public partial class Program;
