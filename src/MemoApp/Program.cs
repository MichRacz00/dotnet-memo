using System.Text.RegularExpressions;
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
    builder.AddEntraAuthentication();
    builder.Services.AddSingleton<Database>();
    builder.Services.AddSingleton<IMemoRepository, CosmosMemoRepository>();
    builder.Services.AddSingleton<IBackgroundStore, BlobBackgroundStore>();
}

builder.Services.AddAuthorization();

var maxUploadBytes = ParseSize(builder.Configuration["spring.servlet.multipart.max-request-size"]) ?? 10L * 1024 * 1024;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxUploadBytes);
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = maxUploadBytes);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // TLS terminates at the Container Apps ingress.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

if (!isTesting)
{
    // Fail fast on startup, like eager bean creation.
    app.Services.GetRequiredService<IMemoRepository>();
    app.Services.GetRequiredService<IBackgroundStore>();
}

app.UseForwardedHeaders();
app.UseAuthentication();
app.UseProtectedPaths();
app.UseStaticFiles();
app.UseAuthorization();

app.MapGet("/", () => Page(app.Environment, "index.html"));
app.MapGet("/dashboard", () => Page(app.Environment, "dashboard/dashboard.html")).RequireAuthorization();
if (!isTesting) app.MapAuthEndpoints(app.Configuration);
app.MapMemoEndpoints();
app.MapUiEndpoints();

app.Run();

static IResult Page(IWebHostEnvironment env, string path)
{
    var file = env.WebRootFileProvider.GetFileInfo(path);
    return file.Exists ? Results.Stream(file.CreateReadStream(), "text/html") : Results.NotFound();
}

static long? ParseSize(string? value)
{
    var m = Regex.Match(value ?? "", @"^\s*(\d+)\s*(KB|MB|GB)?\s*$", RegexOptions.IgnoreCase);
    if (!m.Success) return null;
    var n = long.Parse(m.Groups[1].Value);
    return m.Groups[2].Value.ToUpperInvariant() switch
    {
        "KB" => n * 1024,
        "MB" => n * 1024 * 1024,
        "GB" => n * 1024 * 1024 * 1024,
        _ => n
    };
}

public partial class Program;
