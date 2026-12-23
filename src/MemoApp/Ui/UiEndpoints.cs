using System.Security.Claims;
using Azure.Core;
using MemoApp.Config;
using MemoApp.Memos;
using Microsoft.Extensions.Options;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace MemoApp.Ui;

public interface IBackgroundStore
{
    Task<string> UploadAsync(string blobName, Stream content);
    /// <summary>Returns a read-only SAS URL, or null when the user has no background.</summary>
    Task<string?> GetReadUrlAsync(string blobName);
    Task DeleteAsync(string blobName);
}

public class BlobBackgroundStore : IBackgroundStore
{
    private readonly BlobServiceClient _service;
    private readonly BlobContainerClient _container;

    public BlobBackgroundStore(IOptions<StorageOptions> options, TokenCredential credential)
    {
        _service = new BlobServiceClient(new Uri(options.Value.BlobEndpoint), credential);
        _container = _service.GetBlobContainerClient(options.Value.BackgroundsContainer);
        _container.CreateIfNotExists();
    }

    public async Task<string> UploadAsync(string blobName, Stream content)
    {
        var blob = _container.GetBlobClient(blobName);
        await blob.UploadAsync(content, overwrite: true);
        return blob.Uri.ToString();
    }

    public async Task DeleteAsync(string blobName) =>
        await _container.GetBlobClient(blobName).DeleteIfExistsAsync();

    public async Task<string?> GetReadUrlAsync(string blobName)
    {
        var blob = _container.GetBlobClient(blobName);
        if (!await blob.ExistsAsync()) return null;

        var start = DateTimeOffset.UtcNow.AddMinutes(-5);
        var expiry = DateTimeOffset.UtcNow.AddHours(1);
        UserDelegationKey key = await _service.GetUserDelegationKeyAsync(new BlobGetUserDelegationKeyOptions(expiry) { StartsOn = start });

        var sas = new BlobSasBuilder(BlobSasPermissions.Read, expiry)
        {
            BlobContainerName = _container.Name,
            BlobName = blobName,
            Resource = "b",
            StartsOn = start
        }.ToSasQueryParameters(key, _service.AccountName);

        return blob.Uri + "?" + sas;
    }
}

public static class UiEndpoints
{
    /// <summary>
    /// Blob name of a board's background. The default board keeps the pre-boards name (just the user id) so existing
    /// uploads stay attached to it; other boards use "{userId}/{boardId}".
    /// </summary>
    public static string BackgroundBlobName(string userId, string boardId) =>
        boardId == Board.DefaultId ? userId : $"{userId}/{boardId}";

    public static void MapUiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/ui").RequireAuthorization();

        // ?boardId= selects the board (default board when omitted); boards the user does not own give 404.
        group.MapPost("/background", async (IFormFile image, ClaimsPrincipal user, IBackgroundStore store, IMemoRepository repo, string? boardId) =>
        {
            if (image.Length == 0) return Results.BadRequest("File is empty");
            var userId = Utilities.GetUserId(user)!;
            boardId ??= Board.DefaultId;
            if ((await BoardEndpoints.EnsureBoardsAsync(repo, userId)).All(b => b.Id != boardId)) return Results.NotFound();

            try
            {
                await using var stream = image.OpenReadStream();
                return Results.Text(await store.UploadAsync(BackgroundBlobName(userId, boardId), stream));
            }
            catch (IOException e)
            {
                return Results.Text("Failed to upload image: " + e.Message, statusCode: StatusCodes.Status500InternalServerError);
            }
        }).DisableAntiforgery();

        group.MapGet("/background", async (ClaimsPrincipal user, IBackgroundStore store, IMemoRepository repo, string? boardId) =>
        {
            var userId = Utilities.GetUserId(user)!;
            boardId ??= Board.DefaultId;
            if ((await BoardEndpoints.EnsureBoardsAsync(repo, userId)).All(b => b.Id != boardId)) return Results.NotFound();
            var url = await store.GetReadUrlAsync(BackgroundBlobName(userId, boardId));
            return url is null ? Results.NoContent() : Results.Text(url);
        });
    }
}
