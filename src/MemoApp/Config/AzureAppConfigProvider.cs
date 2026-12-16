using System.Text.Json;
using Azure.Core;
using Azure.Data.AppConfiguration;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace MemoApp.Config;

public record AppConfigSetting(string? Key, string? Value, string? Label, string? ContentType);

/// <summary>Loads settings from Azure App Configuration (resolving Key Vault references) into <see cref="IConfiguration"/>.</summary>
public class AzureAppConfigSource : IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) => new AzureAppConfigProvider();
}

public class AzureAppConfigProvider : ConfigurationProvider
{
    public const string AppConfigEnvVar = "AZURE_APP_CONFIG_ENDPOINT";
    public const string EnvironmentVar = "ENVIRONMENT";
    public const string KeyVaultContentType = "application/vnd.microsoft.appconfig.keyvaultref+json;charset=utf-8";

    public override void Load()
    {
        try
        {
            Console.WriteLine("--- Starting Azure App Config Load ---");

            var endpoint = DotEnv.Resolve(AppConfigEnvVar);
            var envName = DotEnv.Resolve(EnvironmentVar);
            Console.WriteLine($"Resolved Endpoint: {endpoint}");
            Console.WriteLine($"Resolved Environment: {envName}");

            if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(envName))
            {
                throw new InvalidOperationException(
                    $"Missing required configuration: {AppConfigEnvVar} and {EnvironmentVar}");
            }

            TokenCredential credential = new DefaultAzureCredential();
            var client = new ConfigurationClient(new Uri(endpoint), credential);
            var secretClients = new Dictionary<string, SecretClient>();

            // "\0" selects settings without a label; the environment label overrides them.
            var selector = new SettingSelector { LabelFilter = "\0," + envName };
            var settings = client.GetConfigurationSettings(selector)
                .Select(s => new AppConfigSetting(s.Key, s.Value, s.Label, s.ContentType));

            Data = AppConfigLoader.Load(settings, envName, uri => ResolveKeyVaultSecret(uri, credential, secretClients));
            Console.WriteLine("--- Azure Config Loaded Successfully ---");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"FATAL: Failed to load Azure App Configuration: {e.Message}");
            // Fail hard to prevent the app starting with partial config
            throw new InvalidOperationException("Failed to load mandatory Azure App Configuration", e);
        }
    }

    private static string ResolveKeyVaultSecret(Uri secretUri, TokenCredential credential, Dictionary<string, SecretClient> cache)
    {
        var vaultUrl = "https://" + secretUri.Host;
        if (!cache.TryGetValue(vaultUrl, out var client))
        {
            client = new SecretClient(new Uri(vaultUrl), credential);
            cache[vaultUrl] = client;
        }

        return client.GetSecret(AppConfigLoader.SecretName(secretUri)).Value.Value;
    }
}

/// <summary>Pure merge logic for App Configuration settings; separated for testability.</summary>
public static class AppConfigLoader
{
    public static Dictionary<string, string?> Load(
        IEnumerable<AppConfigSetting> settings, string envName, Func<Uri, string> resolveSecret)
    {
        var properties = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        foreach (var setting in settings)
        {
            if (setting.Key is null || setting.Value is null) continue;

            var key = setting.Key;
            var isNew = !properties.ContainsKey(key);
            // Priority: first value wins unless the environment label overrides it.
            if (!isNew && envName != setting.Label) continue;

            var value = setting.Value;
            if (setting.ContentType == AzureAppConfigProvider.KeyVaultContentType)
            {
                try
                {
                    using var doc = JsonDocument.Parse(value);
                    value = resolveSecret(new Uri(doc.RootElement.GetProperty("uri").GetString()!));
                    Console.WriteLine($"Resolved Key Vault Secret for: {key}");
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine($"ERROR: Could not resolve secret for {key}. Using raw value. {e.Message}");
                }
            }

            properties[key] = value;
            Console.WriteLine(isNew ? $"Loaded: {key}" : $"Overwriting with {envName} value: {key}");
        }

        return properties;
    }

    /// <summary>Key Vault secret URI format: /secrets/&lt;name&gt;/&lt;version&gt;.</summary>
    public static string SecretName(Uri secretUri) => secretUri.AbsolutePath.Split('/')[2];
}

public static class DotEnv
{
    /// <summary>Resolves a variable from the process environment, falling back to a local .env file.</summary>
    public static string? Resolve(string name) =>
        Resolve(name, Environment.GetEnvironmentVariable, () => File.Exists(".env") ? File.ReadAllLines(".env") : []);

    public static string? Resolve(string name, Func<string, string?> getEnv, Func<IEnumerable<string>> readEnvFile)
    {
        var value = getEnv(name);
        if (!string.IsNullOrWhiteSpace(value)) return value;

        try
        {
            return readEnvFile()
                .Where(line => line.Trim().StartsWith(name + "=", StringComparison.Ordinal))
                .Select(line => line.Split('=', 2)[1].Trim())
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }
}
