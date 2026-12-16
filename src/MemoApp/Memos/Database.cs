using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Azure.Core;
using Azure.Security.KeyVault.Secrets;
using MemoApp.Config;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

namespace MemoApp.Memos;

public interface IMemoRepository
{
    Task<List<Memo>> GetAllAsync(string userId);
    Task CreateAsync(Memo memo);
    /// <summary>Returns null when the memo does not exist.</summary>
    Task<Memo?> ReadAsync(string id, string userId);
    Task<Memo> ReplaceAsync(Memo memo, string userId);
    Task DeleteAsync(string id, string userId);
}

/// <summary>Connects to Cosmos DB using the key stored in Key Vault ("database-key").</summary>
public class Database
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public CosmosClient CosmosClient { get; }

    public Database(IOptions<KeyVaultOptions> keyVault, IOptions<CosmosOptions> cosmos, TokenCredential credential)
    {
        var secretClient = new SecretClient(new Uri(keyVault.Value.Endpoint), credential);
        var key = secretClient.GetSecret(cosmos.Value.KeySecretName).Value.Value;

        CosmosClient = new CosmosClient(cosmos.Value.Endpoint, key, new CosmosClientOptions
        {
            UseSystemTextJsonSerializerWithOptions = JsonOptions
        });
    }
}

public class CosmosMemoRepository(Database database, IOptions<CosmosOptions> options) : IMemoRepository
{
    private readonly Container _container =
        database.CosmosClient.GetDatabase(options.Value.Database).GetContainer(options.Value.Container);

    public async Task<List<Memo>> GetAllAsync(string userId)
    {
        var query = new QueryDefinition("SELECT * FROM c WHERE c.userId = @userId").WithParameter("@userId", userId);
        var memos = new List<Memo>();
        using var iterator = _container.GetItemQueryIterator<Memo>(query);
        while (iterator.HasMoreResults)
        {
            memos.AddRange(await iterator.ReadNextAsync());
        }
        return memos;
    }

    public Task CreateAsync(Memo memo) => _container.CreateItemAsync(memo, new PartitionKey(memo.UserId));

    public async Task<Memo?> ReadAsync(string id, string userId)
    {
        try
        {
            return (await _container.ReadItemAsync<Memo>(id, new PartitionKey(userId))).Resource;
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<Memo> ReplaceAsync(Memo memo, string userId) =>
        (await _container.ReplaceItemAsync(memo, memo.Id, new PartitionKey(userId))).Resource;

    public async Task DeleteAsync(string id, string userId)
    {
        try
        {
            await _container.DeleteItemAsync<Memo>(id, new PartitionKey(userId));
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
        }
    }
}
