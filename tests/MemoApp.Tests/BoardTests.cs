using System.Net;
using System.Net.Http.Json;
using MemoApp.Memos;

namespace MemoApp.Tests;

public class BoardTests : IClassFixture<TestAppFactory>
{
    private readonly TestAppFactory _factory;

    public BoardTests(TestAppFactory factory) => _factory = factory;

    private static Task<List<Board>?> GetBoards(HttpClient c) =>
        c.GetFromJsonAsync<List<Board>>("/boards", Database.JsonOptions);

    private static async Task<Board> CreateBoard(HttpClient c, string name) =>
        (await (await c.PostAsJsonAsync("/boards", new { name })).Content.ReadFromJsonAsync<Board>(Database.JsonOptions))!;

    private static async Task<Memo> CreateMemo(HttpClient c, string? boardId) =>
        (await (await c.PostAsJsonAsync("/memo/", new { title = "t", type = "StickyNote", boardId }))
            .Content.ReadFromJsonAsync<Memo>(Database.JsonOptions))!;

    [Fact]
    public async Task Boards_RequireAuthentication()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/boards")).StatusCode);
    }

    [Fact]
    public async Task FirstRequest_CreatesDefaultBoard_AndMigratesLegacyMemos()
    {
        _factory.Memos.Items[("legacy", "u-legacy")] = new Memo { Id = "legacy", UserId = "u-legacy", Title = "old", Type = MemoType.BigSheet };
        var client = _factory.CreateUserClient("u-legacy");

        var boards = await GetBoards(client);
        var board = Assert.Single(boards!);
        Assert.Equal(Board.DefaultName, board.Name);
        Assert.Equal(board.Id, _factory.Memos.Items[("legacy", "u-legacy")].BoardId);

        Assert.Single((await GetBoards(client))!);
        var memos = await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={board.Id}", Database.JsonOptions);
        Assert.Equal("old", Assert.Single(memos!).Title);
    }

    [Fact]
    public async Task NewUser_GetsBoardNamedDefault()
    {
        var board = Assert.Single((await GetBoards(_factory.CreateUserClient("u-new")))!);
        Assert.Equal(("board-default", "Default"), (board.Id, board.Name));
    }

    [Fact]
    public async Task UserWithBoardsButNoDefault_GetsDefaultBoardFirst()
    {
        var other = new Board { Id = "board-x", UserId = "u-nodefault", Name = "Work", CreatedAt = DateTimeOffset.UtcNow };
        _factory.Memos.Boards[(other.Id!, "u-nodefault")] = other;

        var boards = (await GetBoards(_factory.CreateUserClient("u-nodefault")))!;
        Assert.Equal(["board-default", "board-x"], boards.Select(b => b.Id));
        Assert.Equal("Work", boards[1].Name);
    }

    [Fact]
    public async Task CreateRenameValidate()
    {
        var client = _factory.CreateUserClient("u-crud");
        await GetBoards(client);

        var board = await CreateBoard(client, "  Work  ");
        Assert.Equal("Work", board.Name);
        Assert.Equal(2, (await GetBoards(client))!.Count);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/boards", new { name = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/boards", new { name = new string('x', 61) })).StatusCode);

        var renamed = await client.PatchAsJsonAsync($"/boards/{board.Id}", new { name = "Home" });
        Assert.Equal("Home", (await renamed.Content.ReadFromJsonAsync<Board>(Database.JsonOptions))!.Name);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync($"/boards/{board.Id}", new { name = "" })).StatusCode);
    }

    [Fact]
    public async Task Memos_AreSeparatedPerBoard_AndDefaultToFirstBoard()
    {
        var client = _factory.CreateUserClient("u-sep");
        var first = (await GetBoards(client))![0];
        var second = await CreateBoard(client, "Second");

        var a = await CreateMemo(client, null);
        var b = await CreateMemo(client, second.Id);
        Assert.Equal(first.Id, a.BoardId);

        var onFirst = await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={first.Id}", Database.JsonOptions);
        var onSecond = await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={second.Id}", Database.JsonOptions);
        Assert.Equal(a.Id, Assert.Single(onFirst!).Id);
        Assert.Equal(b.Id, Assert.Single(onSecond!).Id);

        // Moving a note never changes its board.
        var patch = await client.PatchAsJsonAsync("/memo/coordinates", new { id = b.Id, x = 5, y = 6, boardId = first.Id, type = "StickyNote" });
        Assert.Equal(second.Id, (await patch.Content.ReadFromJsonAsync<Memo>(Database.JsonOptions))!.BoardId);

        Assert.Equal(HttpStatusCode.BadRequest, (await CreatePostRaw(client, "board-nope")).StatusCode);
    }

    private static Task<HttpResponseMessage> CreatePostRaw(HttpClient c, string boardId) =>
        c.PostAsJsonAsync("/memo/", new { title = "t", type = "StickyNote", boardId });

    [Fact]
    public async Task DeleteBoard_RemovesItsMemos_AndKeepsLastBoard()
    {
        var client = _factory.CreateUserClient("u-del");
        var first = (await GetBoards(client))![0];
        var second = await CreateBoard(client, "Second");
        await CreateMemo(client, first.Id);
        await CreateMemo(client, second.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/boards/{second.Id}")).StatusCode);
        var remaining = await client.GetFromJsonAsync<List<Memo>>("/memo/all", Database.JsonOptions);
        Assert.Equal(first.Id, Assert.Single(remaining!).BoardId);

        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/boards/{first.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/boards/{second.Id}")).StatusCode);
        Assert.Single((await GetBoards(client))!);
    }

    [Fact]
    public async Task DefaultBoard_CannotBeDeleted_EvenWithOtherBoards()
    {
        var client = _factory.CreateUserClient("u-default");
        var first = (await GetBoards(client))![0];
        Assert.Equal(Board.DefaultId, first.Id);
        await CreateBoard(client, "Other");
        await CreateMemo(client, first.Id);

        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/boards/{first.Id}")).StatusCode);
        Assert.Equal(2, (await GetBoards(client))!.Count);
        Assert.Single((await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={first.Id}", Database.JsonOptions))!);
    }

    [Fact]
    public async Task Boards_AreScopedToUser()
    {
        var alice = _factory.CreateUserClient("u-alice");
        var bob = _factory.CreateUserClient("u-bob");
        var board = await CreateBoard(alice, "Private");
        await CreateMemo(alice, board.Id);

        Assert.DoesNotContain(await GetBoards(bob) ?? [], b => b.Id == board.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PatchAsJsonAsync($"/boards/{board.Id}", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/boards/{board.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await CreatePostRaw(bob, board.Id!)).StatusCode);
        Assert.Contains(await GetBoards(alice) ?? [], b => b.Id == board.Id);
    }

    private static async Task<Memo> CreateTyped(HttpClient c, string boardId, string type, string title) =>
        (await (await c.PostAsJsonAsync("/memo/", new { title, type, boardId, x = 1, y = 1 }))
            .Content.ReadFromJsonAsync<Memo>(Database.JsonOptions))!;

    [Fact]
    public async Task Cleanup_CascadesPerType_AndOnlyTouchesThatBoard()
    {
        var client = _factory.CreateUserClient("u-clean");
        var main = (await GetBoards(client))![0];
        var other = await CreateBoard(client, "Other");
        await CreateTyped(client, main.Id!, "StickyNote", "s1");
        await CreateTyped(client, main.Id!, "BigSheet", "b1");
        await CreateTyped(client, main.Id!, "StickyNote", "s2");
        await CreateTyped(client, main.Id!, "StickyNote", "s3");
        await CreateTyped(client, other.Id!, "StickyNote", "o1");

        var response = await client.PostAsJsonAsync($"/boards/{main.Id}/cleanup", new { width = 1000, height = 800 });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var memos = (await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={main.Id}", Database.JsonOptions))!
            .ToDictionary(m => m.Title!);
        Assert.Equal((200, 160), (memos["s1"].X, memos["s1"].Y));
        Assert.Equal((235, 188), (memos["s2"].X, memos["s2"].Y));
        Assert.Equal((270, 216), (memos["s3"].X, memos["s3"].Y));
        Assert.Equal((620, 64), (memos["b1"].X, memos["b1"].Y));

        await CreateTyped(client, main.Id!, "BigSheet", "b2");
        await client.PostAsJsonAsync($"/boards/{main.Id}/cleanup", new { width = 1000, height = 800 });
        memos = (await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={main.Id}", Database.JsonOptions))!.ToDictionary(m => m.Title!);
        Assert.Equal((635, 100), (memos["b2"].X, memos["b2"].Y));

        await client.PostAsJsonAsync($"/boards/{main.Id}/cleanup", new { width = 500, height = 800 });
        memos = (await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={main.Id}", Database.JsonOptions))!.ToDictionary(m => m.Title!);
        Assert.Equal(148, memos["b1"].X); // capped so the 352px sheet stays on screen

        var o1 = Assert.Single((await client.GetFromJsonAsync<List<Memo>>($"/memo/all?boardId={other.Id}", Database.JsonOptions))!);
        Assert.Equal((1, 1), (o1.X, o1.Y));
    }

    [Fact]
    public async Task Cleanup_Validates_RequiresAuth_AndHidesForeignBoards()
    {
        var alice = _factory.CreateUserClient("u-clean-a");
        var bob = _factory.CreateUserClient("u-clean-b");
        await GetBoards(alice);
        var board = await CreateBoard(alice, "Private");
        var memo = await CreateTyped(alice, board.Id!, "StickyNote", "mine");

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _factory.CreateClient().PostAsJsonAsync($"/boards/{board.Id}/cleanup", new { width = 10, height = 10 })).StatusCode);
        foreach (var body in new[] { new { width = 0, height = 10 }, new { width = 10, height = -1 }, new { width = 20001, height = 10 } })
            Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostAsJsonAsync($"/boards/{board.Id}/cleanup", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PostAsJsonAsync("/boards/board-nope/cleanup", new { width = 10, height = 10 })).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsJsonAsync($"/boards/{board.Id}/cleanup", new { width = 1000, height = 800 })).StatusCode);
        Assert.Equal(1, _factory.Memos.Items[(memo.Id!, "u-clean-a")].X);
    }

    private static Task<HttpResponseMessage> UploadBackground(HttpClient c, string? boardId)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "image", "bg.png" } };
        return c.PostAsync(boardId is null ? "/ui/background" : $"/ui/background?boardId={boardId}", form);
    }

    [Fact]
    public async Task Background_IsPerBoard_NewBoardsStartWithDefaultLook()
    {
        var client = _factory.CreateUserClient("u-bg");
        await GetBoards(client);
        var other = await CreateBoard(client, "Other");

        Assert.Equal(HttpStatusCode.OK, (await UploadBackground(client, null)).StatusCode);
        Assert.True(_factory.Backgrounds.Blobs.ContainsKey("u-bg"));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/ui/background?boardId={Board.DefaultId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync($"/ui/background?boardId={other.Id}")).StatusCode);

        await UploadBackground(client, other.Id);
        Assert.True(_factory.Backgrounds.Blobs.ContainsKey($"u-bg/{other.Id}"));
        Assert.Contains($"u-bg/{other.Id}", await (await client.GetAsync($"/ui/background?boardId={other.Id}")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Background_ForeignOrUnknownBoard_Is404()
    {
        var owner = _factory.CreateUserClient("u-bg-owner");
        await GetBoards(owner);
        var board = await CreateBoard(owner, "Mine");
        var intruder = _factory.CreateUserClient("u-bg-intruder");

        Assert.Equal(HttpStatusCode.NotFound, (await UploadBackground(intruder, board.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await intruder.GetAsync($"/ui/background?boardId={board.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadBackground(owner, "board-nope")).StatusCode);
        Assert.False(_factory.Backgrounds.Blobs.ContainsKey($"u-bg-intruder/{board.Id}"));
    }

    [Fact]
    public async Task DeletingBoard_RemovesItsBackground()
    {
        var client = _factory.CreateUserClient("u-bg-del");
        await GetBoards(client);
        var board = await CreateBoard(client, "Temp");
        await UploadBackground(client, board.Id);
        await UploadBackground(client, null);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/boards/{board.Id}")).StatusCode);
        Assert.False(_factory.Backgrounds.Blobs.ContainsKey($"u-bg-del/{board.Id}"));
        Assert.True(_factory.Backgrounds.Blobs.ContainsKey("u-bg-del"));
    }
}