using MemoApp.Config;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MemoApp.Tests;

public class OptionsTests
{
    private static ServiceProvider Build(Dictionary<string, string?> values)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddValidatedOptions<CosmosOptions>(CosmosOptions.Section);
        services.AddValidatedOptions<AzureAdOptions>(AzureAdOptions.Section);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Cosmos_BindsDotNetStyleKeysWithDefaults()
    {
        using var sp = Build(new() { ["Cosmos:Endpoint"] = "https://x.documents.azure.com/" });
        var o = sp.GetRequiredService<IOptions<CosmosOptions>>().Value;
        Assert.Equal("https://x.documents.azure.com/", o.Endpoint);
        Assert.Equal("memo", o.Database);
        Assert.Equal("memo-cards", o.Container);
    }

    [Fact]
    public void Cosmos_MissingEndpoint_FailsValidation()
    {
        using var sp = Build([]);
        Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<CosmosOptions>>().Value);
    }

    [Fact]
    public void AzureAd_RequiresClientCredentials()
    {
        using var sp = Build(new() { ["AzureAd:ClientId"] = "id" });
        Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<AzureAdOptions>>().Value);
    }
}
