using System.Security.Claims;

namespace MemoApp.Memos;

public static class BoardEndpoints
{
    /// <summary>
    /// Returns the user's boards (oldest first). Lazily creates the default board for new users and moves
    /// memos that predate boards (no BoardId) onto the oldest board, so no existing data is lost.
    /// </summary>
    public static async Task<List<Board>> EnsureBoardsAsync(IMemoRepository repo, string userId)
    {
        var boards = await repo.GetBoardsAsync(userId);
        if (boards.Count == 0)
        {
            await repo.CreateBoardAsync(new Board
            {
                Id = Board.DefaultId,
                UserId = userId,
                Name = Board.DefaultName,
                CreatedAt = DateTimeOffset.UtcNow
            });
            boards = await repo.GetBoardsAsync(userId);
        }

        boards = boards.OrderBy(b => b.CreatedAt).ThenBy(b => b.Id, StringComparer.Ordinal).ToList();

        foreach (var memo in (await repo.GetAllAsync(userId)).Where(m => m.BoardId is null))
        {
            memo.BoardId = boards[0].Id;
            await repo.ReplaceAsync(memo, userId);
        }
        return boards;
    }

    public static void MapBoardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/boards").RequireAuthorization();

        group.MapGet("/", (ClaimsPrincipal user, IMemoRepository repo) =>
            EnsureBoardsAsync(repo, Utilities.GetUserId(user)!));

        group.MapPost("/", async (BoardRequest request, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            var name = Board.NormalizeName(request.Name);
            if (name is null) return Results.BadRequest($"Name is required and at most {Board.MaxNameLength} characters");

            await EnsureBoardsAsync(repo, userId);
            var board = new Board
            {
                Id = Board.IdPrefix + Guid.NewGuid(),
                UserId = userId,
                Name = name,
                CreatedAt = DateTimeOffset.UtcNow
            };
            await repo.CreateBoardAsync(board);
            return Results.Ok(board);
        });

        group.MapPatch("/{id}", async (string id, BoardRequest request, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            var name = Board.NormalizeName(request.Name);
            if (name is null) return Results.BadRequest($"Name is required and at most {Board.MaxNameLength} characters");

            var board = await repo.ReadBoardAsync(id, userId);
            if (board is null) return Results.NotFound();

            board.Name = name;
            return Results.Ok(await repo.ReplaceBoardAsync(board, userId));
        });

        group.MapDelete("/{id}", async (string id, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            var boards = await EnsureBoardsAsync(repo, userId);
            if (boards.All(b => b.Id != id)) return Results.NotFound();
            if (boards.Count == 1) return Results.Conflict("The last board cannot be deleted");

            foreach (var memo in (await repo.GetAllAsync(userId)).Where(m => m.BoardId == id))
            {
                await repo.DeleteAsync(memo.Id!, userId);
            }
            await repo.DeleteBoardAsync(id, userId);
            return Results.NoContent();
        });
    }
}
