using System.Security.Claims;
using MemoApp.Ui;

namespace MemoApp.Memos;

/// <summary>Viewport size (pixels) the client wants the cascade laid out for.</summary>
public record CleanupRequest(int Width, int Height);

public static class BoardEndpoints
{
    /// <summary>Where a type's cascade starts and how far each following note moves, as fractions of the viewport.</summary>
    public record Cascade(double StartX, double StartY, double StepX, double StepY);

    /// <summary>Sticky notes: start at 20% / 20% of the viewport, +3.5% right and down per note.</summary>
    public static readonly Cascade StickyCascade = new(0.20, 0.20, 0.035, 0.035);

    /// <summary>
    /// Big sheets (the "Notepad" button): a tight, steep cascade at the upper right: start at 62% / 8%,
    /// +1.5% right and +4.5% down per sheet. The sheet's left edge is also capped so a 352px sheet (350px + border) stays on screen.
    /// </summary>
    public static readonly Cascade SheetCascade = new(0.62, 0.08, 0.015, 0.045);

    public const int SheetWidthPx = 352;

    public static Cascade CascadeFor(MemoType? type) => type == MemoType.BigSheet ? SheetCascade : StickyCascade;
    public const int MaxViewportSize = 20000;

    /// <summary>
    /// Returns the user's boards (oldest first). Lazily creates the default board ("Default", id board-default) when
    /// the user has none, or has boards but lost/never had the default one, and moves memos that predate boards
    /// (no BoardId) onto the oldest board, so no existing data is lost.
    /// </summary>
    public static async Task<List<Board>> EnsureBoardsAsync(IMemoRepository repo, string userId)
    {
        var boards = await repo.GetBoardsAsync(userId);
        if (boards.All(b => b.Id != Board.DefaultId))
        {
            await repo.CreateBoardAsync(new Board
            {
                Id = Board.DefaultId,
                UserId = userId,
                Name = Board.DefaultName,
                CreatedAt = boards.Count == 0 ? DateTimeOffset.UtcNow : boards.Min(b => b.CreatedAt).AddSeconds(-1)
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

        group.MapDelete("/{id}", async (string id, ClaimsPrincipal user, IMemoRepository repo, IBackgroundStore backgrounds) =>
        {
            var userId = Utilities.GetUserId(user)!;
            var boards = await EnsureBoardsAsync(repo, userId);
            if (boards.All(b => b.Id != id)) return Results.NotFound();
            if (id == Board.DefaultId) return Results.Conflict("The default board cannot be deleted");
            if (boards.Count == 1) return Results.Conflict("The last board cannot be deleted");

            foreach (var memo in (await repo.GetAllAsync(userId)).Where(m => m.BoardId == id))
            {
                await repo.DeleteAsync(memo.Id!, userId);
            }
            await repo.DeleteBoardAsync(id, userId);
            await backgrounds.DeleteAsync(UiEndpoints.BackgroundBlobName(userId, id));
            return Results.NoContent();
        });

        // Cascades the board's memos, one cascade per type. Order within a type is the order of GET /memo/all
        // (repository order), so the first note of each type ends up at the origin and, client-side, on top.
        group.MapPost("/{id}/cleanup", async (string id, CleanupRequest request, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            if (request.Width is < 1 or > MaxViewportSize || request.Height is < 1 or > MaxViewportSize)
                return Results.BadRequest($"Width and height must be between 1 and {MaxViewportSize}");

            var boards = await EnsureBoardsAsync(repo, userId);
            if (boards.All(b => b.Id != id)) return Results.NotFound();

            var memos = (await repo.GetAllAsync(userId)).Where(m => m.BoardId == id).ToList();
            foreach (var byType in memos.GroupBy(m => m.Type))
            {
                var n = 0;
                var spec = CascadeFor(byType.Key);
                foreach (var memo in byType)
                {
                    var x = (int)Math.Round(request.Width * (spec.StartX + spec.StepX * n));
                    if (memo.Type == MemoType.BigSheet) x = Math.Max(0, Math.Min(x, request.Width - SheetWidthPx));
                    memo.X = x;
                    memo.Y = (int)Math.Round(request.Height * (spec.StartY + spec.StepY * n));
                    await repo.ReplaceAsync(memo, userId);
                    n++;
                }
            }
            return Results.NoContent();
        });
    }
}
