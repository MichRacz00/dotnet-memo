using System.Security.Claims;

namespace MemoApp.Memos;

public static class MemoEndpoints
{
    public static void MapMemoEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/memo").RequireAuthorization();

        group.MapGet("/all", async (string? boardId, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            await BoardEndpoints.EnsureBoardsAsync(repo, userId);
            var memos = await repo.GetAllAsync(userId);
            return boardId is null ? memos : memos.Where(m => m.BoardId == boardId).ToList();
        });

        group.MapPost("/", async (Memo newMemo, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            var boards = await BoardEndpoints.EnsureBoardsAsync(repo, userId);
            if (newMemo.BoardId is not null && boards.All(b => b.Id != newMemo.BoardId))
                return Results.BadRequest("Unknown board");

            newMemo.Id = Guid.NewGuid().ToString();
            newMemo.UserId = userId;
            newMemo.BoardId ??= boards[0].Id;
            await repo.CreateAsync(newMemo);
            return Results.Ok(newMemo);
        });

        group.MapPatch("/coordinates", async (Memo updatedMemo, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            if (updatedMemo.Id is null) return Results.NotFound();

            var existing = await repo.ReadAsync(updatedMemo.Id, userId);
            if (existing is null) return Results.NotFound();
            if (existing.UserId != userId) return Results.StatusCode(StatusCodes.Status403Forbidden);

            // The partition key is always the caller; never trust the body's owner.
            updatedMemo.UserId = userId;
            updatedMemo.BoardId = existing.BoardId;
            return Results.Ok(await repo.ReplaceAsync(updatedMemo, userId));
        });

        group.MapDelete("/{id}", async (string id, ClaimsPrincipal user, IMemoRepository repo) =>
        {
            var userId = Utilities.GetUserId(user)!;
            var existing = await repo.ReadAsync(id, userId);
            if (existing is null) return Results.Ok();
            if (existing.UserId != userId) return Results.StatusCode(StatusCodes.Status403Forbidden);

            await repo.DeleteAsync(id, userId);
            return Results.Ok();
        });
    }
}
