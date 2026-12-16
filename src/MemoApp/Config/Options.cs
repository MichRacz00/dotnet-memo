using System.ComponentModel.DataAnnotations;

namespace MemoApp.Config;

public sealed class AzureAdOptions
{
    public const string Section = "AzureAd";

    [Required] public string ClientId { get; set; } = "";
    [Required] public string ClientSecret { get; set; } = "";
    /// <summary>"common" accepts work, school and personal Microsoft accounts.</summary>
    [Required] public string TenantId { get; set; } = "common";
    [Required] public string PostLogoutRedirectUri { get; set; } = "/";
}

public sealed class KeyVaultOptions
{
    public const string Section = "KeyVault";

    [Required, Url] public string Endpoint { get; set; } = "";
}

public sealed class CosmosOptions
{
    public const string Section = "Cosmos";

    [Required, Url] public string Endpoint { get; set; } = "";
    [Required] public string Database { get; set; } = "memo";
    [Required] public string Container { get; set; } = "memo-cards";
    /// <summary>Name of the Key Vault secret holding the Cosmos account key.</summary>
    [Required] public string KeySecretName { get; set; } = "database-key";
}

public sealed class StorageOptions
{
    public const string Section = "Storage";

    [Required, Url] public string BlobEndpoint { get; set; } = "";
    [Required] public string BackgroundsContainer { get; set; } = "backgrounds";
}

public sealed class UploadOptions
{
    public const string Section = "Upload";

    [Range(1, int.MaxValue)] public long MaxRequestSizeBytes { get; set; } = 10L * 1024 * 1024;
}

public static class OptionsExtensions
{
    public static IServiceCollection AddValidatedOptions<T>(this IServiceCollection services, string section)
        where T : class =>
        services.AddOptions<T>().BindConfiguration(section).ValidateDataAnnotations().ValidateOnStart().Services;
}
