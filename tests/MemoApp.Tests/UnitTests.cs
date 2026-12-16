using System.Security.Claims;
using System.Text.Json;
using MemoApp.Config;
using MemoApp.Memos;

namespace MemoApp.Tests;

public class UnitTests
{
    [Theory]
    [InlineData("\"stickynote\"", MemoType.StickyNote)]
    [InlineData("\" BigSheet \"", MemoType.BigSheet)]
    public void MemoType_ParsesCaseInsensitively(string json, MemoType expected) =>
        Assert.Equal(expected, JsonSerializer.Deserialize<MemoType>(json));

    [Fact]
    public void MemoType_RejectsUnknown() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MemoType>("\"other\""));

    [Fact]
    public void FilterClaims_KeepsOnlyAllowedClaims()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("oid", "1"), new Claim("name", "N"), new Claim("secret", "x")]));
        var filtered = Utilities.FilterClaims(principal);
        Assert.Equal(2, filtered.Count);
        Assert.Equal("1", filtered["oid"]);
    }

    [Fact]
    public void AppConfigLoader_EnvironmentLabelOverridesUnlabeled()
    {
        var settings = new[]
        {
            new AppConfigSetting("a", "default", null, "text/plain"),
            new AppConfigSetting("a", "prod", "production", "text/plain"),
            new AppConfigSetting("b", "other", "staging", "text/plain"),
            new AppConfigSetting("c", null, null, null),
        };
        var result = AppConfigLoader.Load(settings, "production", _ => throw new InvalidOperationException());
        Assert.Equal("prod", result["a"]);
        Assert.Equal("other", result["b"]);
        Assert.False(result.ContainsKey("c"));
    }

    [Fact]
    public void AppConfigLoader_ResolvesKeyVaultReferences_AndFallsBackToRawValue()
    {
        const string secretJson = "{\"uri\":\"https://kv-x.vault.azure.net/secrets/client-secret/abc\"}";
        var settings = new[]
        {
            new AppConfigSetting("ok", secretJson, null, AzureAppConfigProvider.KeyVaultContentType),
            new AppConfigSetting("bad", secretJson, null, AzureAppConfigProvider.KeyVaultContentType),
        };
        var result = AppConfigLoader.Load(settings, "production",
            uri => uri.Host == "kv-x.vault.azure.net" && AppConfigLoader.SecretName(uri) == "client-secret"
                ? "s3cret" : throw new Exception());
        Assert.Equal("s3cret", result["ok"]);

        var failing = AppConfigLoader.Load(settings, "production", _ => throw new Exception("boom"));
        Assert.Equal(secretJson, failing["bad"]);
    }

    [Fact]
    public void DotEnv_PrefersEnvironmentThenFile()
    {
        var file = () => new[] { "FOO = x", "ENVIRONMENT=localdev", "OTHER=1" };
        Assert.Equal("localdev", DotEnv.Resolve("ENVIRONMENT", _ => null, file));
        Assert.Equal("cloud", DotEnv.Resolve("ENVIRONMENT", _ => "cloud", file));
        Assert.Null(DotEnv.Resolve("MISSING", _ => null, file));
    }
}
