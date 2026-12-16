using System.Security.Claims;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace MemoApp.Ui;

public interface IBackgroundStore
{
    Task<string> UploadAsync(string blobName, Stream content);
    /// <summary>Returns a read-only SAS URL, or null when the user has no background.</summary>
    Task<string?> GetReadUrlAsync(string blobName);
}

public class BlobBackgroundStore : IBackgroundStore
{
    private readonly BlobServiceClient _service;
    private readonly BlobContainerClient _container;

    public BlobBackgroundStore(IConfiguration configuration)
    {
        var endpoint = configuration["spring.cloud.azure.storage.blob.endpoint"]
            ?? throw new InvalidOperationException("Missing configuration: spring.cloud.azure.storage.blob.endpoint");
        _service = new BlobServiceClient(new Uri(endpoint), new DefaultAzureCredential());
        _container = _service.GetBlobContainerClient("backgrounds");
        _container.CreateIfNotExists();
    }

    public async Task<string> UploadAsync(string blobName, Stream content)
    {
        var blob = _container.GetBlobClient(blobName);
        await blob.UploadAsync(content, overwrite: true);
        return blob.Uri.ToString();
    }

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
    public static void MapUiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/ui").RequireAuthorization();

        group.MapPost("/background", async (IFormFile image, ClaimsPrincipal user, IBackgroundStore store) =>
        {
            if (image.Length == 0) return Results.BadRequest("File is empty");

            try
            {
                await using var stream = image.OpenReadStream();
                return Results.Text(await store.UploadAsync(Utilities.GetUserId(user)!, stream));
            }
            catch (IOException e)
            {
                return Results.Text("Failed to upload image: " + e.Message, statusCode: StatusCodes.Status500InternalServerError);
            }
        }).DisableAntiforgery();

        group.MapGet("/background", async (ClaimsPrincipal user, IBackgroundStore store) =>
        {
            var url = await store.GetReadUrlAsync(user.FindFirst("oid")!.Value);
            return url is null ? Results.NoContent() : Results.Text(url);
        });
    }
}
