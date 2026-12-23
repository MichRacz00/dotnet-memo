using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using MemoApp.Memos;
using MemoApp.Ui;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MemoApp.Tests;

public class FakeMemoRepository : IMemoRepository
{
    public Dictionary<(string Id, string UserId), Memo> Items { get; } = new();

    public Task<List<Memo>> GetAllAsync(string userId) =>
        Task.FromResult(Items.Values.Where(m => m.UserId == userId).ToList());

    public Task CreateAsync(Memo memo)
    {
        Items[(memo.Id!, memo.UserId!)] = memo;
        return Task.CompletedTask;
    }

    public Task<Memo?> ReadAsync(string id, string userId) =>
        Task.FromResult(Items.GetValueOrDefault((id, userId)));

    public Task<Memo> ReplaceAsync(Memo memo, string userId)
    {
        Items[(memo.Id!, userId)] = memo;
        return Task.FromResult(memo);
    }

    public Task DeleteAsync(string id, string userId)
    {
        Items.Remove((id, userId));
        return Task.CompletedTask;
    }

    public Dictionary<(string Id, string UserId), Board> Boards { get; } = new();

    public Task<List<Board>> GetBoardsAsync(string userId) =>
        Task.FromResult(Boards.Values.Where(b => b.UserId == userId).ToList());

    public Task<Board?> ReadBoardAsync(string id, string userId) =>
        Task.FromResult(Boards.GetValueOrDefault((id, userId)));

    public Task CreateBoardAsync(Board board)
    {
        Boards.TryAdd((board.Id!, board.UserId!), board);
        return Task.CompletedTask;
    }

    public Task<Board> ReplaceBoardAsync(Board board, string userId)
    {
        Boards[(board.Id!, userId)] = board;
        return Task.FromResult(board);
    }

    public Task DeleteBoardAsync(string id, string userId)
    {
        Boards.Remove((id, userId));
        return Task.CompletedTask;
    }
}

public class FakeBackgroundStore : IBackgroundStore
{
    public Dictionary<string, byte[]> Blobs { get; } = new();

    public async Task<string> UploadAsync(string blobName, Stream content)
    {
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms);
        Blobs[blobName] = ms.ToArray();
        return $"https://storage.test/backgrounds/{blobName}";
    }

    public Task DeleteAsync(string blobName)
    {
        Blobs.Remove(blobName);
        return Task.CompletedTask;
    }

    public Task<string?> GetReadUrlAsync(string blobName) =>
        Task.FromResult(Blobs.ContainsKey(blobName) ? $"https://storage.test/backgrounds/{blobName}?sas" : null);
}

/// <summary>Authenticates requests carrying an "X-Test-User" header (the value becomes the oid claim).</summary>
public class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-User", out var oid)) return Task.FromResult(AuthenticateResult.NoResult());

        var identity = new ClaimsIdentity([new Claim("oid", oid.ToString()), new Claim("name", "Tester")], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

public class TestAppFactory : WebApplicationFactory<Program>
{
    public FakeMemoRepository Memos { get; } = new();
    public FakeBackgroundStore Backgrounds { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IMemoRepository>(Memos);
            services.AddSingleton<IBackgroundStore>(Backgrounds);
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
        });
    }

    public HttpClient CreateUserClient(string oid)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-User", oid);
        return client;
    }
}

public class EndpointTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;

    public EndpointTests(TestAppFactory factory) => _factory = factory;

    [Theory]
    [InlineData("/memo/all")]
    [InlineData("/dashboard")]
    [InlineData("/dashboard/script.js")]
    [InlineData("/ui/background")]
    public async Task ProtectedPaths_RequireAuthentication(string path)
    {
        var response = await _factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/css/app.css")]
    [InlineData("/css/tokens.css")]
    [InlineData("/favicon.svg")]
    [InlineData("/login-redirect.js")]
    public async Task PublicPaths_AreServedAnonymously(string path)
    {
        var response = await _factory.CreateClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Dashboard_IsServedToAuthenticatedUser()
    {
        var response = await _factory.CreateUserClient("u1").GetAsync("/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Dashboard_HasRecycleBin()
    {
        var html = await _factory.CreateUserClient("u1").GetStringAsync("/dashboard");
        Assert.Contains("id=\"recycleBin\"", html);
    }

    [Fact]
    public async Task Memos_CreateListUpdateDelete_AreScopedToUser()
    {
        var alice = _factory.CreateUserClient("alice");
        var bob = _factory.CreateUserClient("bob");

        var created = await (await alice.PostAsJsonAsync("/memo/",
            new { title = "t", content = "c", x = 1, y = 2, type = "stickynote", userId = "mallory" }))
            .Content.ReadFromJsonAsync<Memo>(Database.JsonOptions);
        Assert.NotNull(created);
        Assert.Equal("alice", created.UserId);
        Assert.Equal(MemoType.StickyNote, created.Type);
        Assert.True(Guid.TryParse(created.Id, out _));

        var aliceMemos = await alice.GetFromJsonAsync<List<Memo>>("/memo/all", Database.JsonOptions);
        Assert.Single(aliceMemos!);
        Assert.Empty((await bob.GetFromJsonAsync<List<Memo>>("/memo/all", Database.JsonOptions))!);

        var patch = await alice.PatchAsJsonAsync("/memo/coordinates",
            new { id = created.Id, title = "t", content = "c", x = 50, y = 60, type = "StickyNote" });
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.Equal(50, (await patch.Content.ReadFromJsonAsync<Memo>(Database.JsonOptions))!.X);

        var bobPatch = await bob.PatchAsJsonAsync("/memo/coordinates", new { id = created.Id, x = 1, y = 1 });
        Assert.Equal(HttpStatusCode.NotFound, bobPatch.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await alice.DeleteAsync($"/memo/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.DeleteAsync($"/memo/{created.Id}")).StatusCode);
        Assert.Empty((await alice.GetFromJsonAsync<List<Memo>>("/memo/all", Database.JsonOptions))!);
    }

    [Fact]
    public async Task Memo_SerializesTypeAsDisplayName()
    {
        var alice = _factory.CreateUserClient("carol");
        await alice.PostAsJsonAsync("/memo/", new { title = "t", type = "BigSheet" });
        var json = await alice.GetStringAsync("/memo/all");
        Assert.Contains("\"type\":\"BigSheet\"", json);
        Assert.Contains("\"userId\":\"carol\"", json);
    }

    [Fact]
    public async Task Background_UploadAndFetch()
    {
        var client = _factory.CreateUserClient("dave");
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/ui/background")).StatusCode);

        using var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "image", "bg.png" } };
        var upload = await client.PostAsync("/ui/background", form);
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        Assert.Equal("https://storage.test/backgrounds/dave", await upload.Content.ReadAsStringAsync());

        var get = await client.GetAsync("/ui/background");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.EndsWith("?sas", await get.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DefaultBackgroundImage_IsServed()
    {
        var response = await _factory.CreateClient().GetAsync("/images/default-background.png");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task StaticFiles_AreRevalidated_NotHeuristicallyCached()
    {
        var response = await _factory.CreateClient().GetAsync("/images/default-background.png");
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task Background_EmptyFileIsRejected()
    {
        using var form = new MultipartFormDataContent { { new ByteArrayContent([]), "image", "bg.png" } };
        var response = await _factory.CreateUserClient("erin").PostAsync("/ui/background", form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
