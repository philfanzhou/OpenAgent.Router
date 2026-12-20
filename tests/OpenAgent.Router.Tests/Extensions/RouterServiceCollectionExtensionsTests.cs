using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenAgent.Router.Options;
using Xunit;
using Yarp.ReverseProxy.Forwarder;

namespace OpenAgent.Router.Tests.Extensions;

public class RouterServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DedicatedModelConfiguration_IsRequiredOnlyWhenEnabled(bool enabled)
    {
        var settings = CreateValidSettings();
        settings["RouterSettings:IntentRecognition:Enabled"] = enabled.ToString();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouterRuntime(configuration);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<DecisionModelOptions>>();
        if (enabled) Assert.Throws<OptionsValidationException>(() => options.Value);
        else Assert.NotNull(options.Value);
    }

    [Fact]
    public void AddRouterRuntime_ValidProviderConfiguration_BindsProviderAndIntentOptions()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(CreateValidSettings())
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouterRuntime(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        AgentProviderOptions providers = provider
            .GetRequiredService<IOptions<AgentProviderOptions>>()
            .Value;
        IntentRecognitionOptions intent = provider
            .GetRequiredService<IOptions<IntentRecognitionOptions>>()
            .Value;

        Assert.Equal("self-engine", providers.DefaultProviderId);
        Assert.Equal("OpenAgentEngine", Assert.Single(providers.Providers).Type);
        Assert.Equal("general", intent.FallbackAgentId);
        Assert.Equal(0.75, intent.MinimumConfidence);
    }

    [Fact]
    public void AddRouterRuntime_DefaultConfiguration_ResolvesBuiltInProvider()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(CreateValidSettings())
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(configuration);
        services.AddHttpForwarder();
        services.AddRouterRuntime(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        IAgentProviderRegistry registry = provider
            .GetRequiredService<IAgentProviderRegistry>();

        Assert.Equal("self-engine", registry.DefaultProvider.Id);
        Assert.Single(registry.Providers);
    }

    [Fact]
    public void AddRouterRuntime_WithoutRedis_RegistersOperationalMemoryCaches()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(CreateValidSettings())
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouterRuntime(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        IQueryCache queryCache = provider.GetRequiredService<IQueryCache>();
        IIdempotencyStore idempotencyStore = provider.GetRequiredService<IIdempotencyStore>();

        Assert.IsType<RouterQueryCache>(queryCache);
        Assert.IsType<IdempotencyStore>(idempotencyStore);
    }

    [Theory]
    [InlineData("missing-default")]
    [InlineData("unknown-default")]
    [InlineData("duplicate-provider")]
    [InlineData("missing-type")]
    public void AddRouterRuntime_InvalidProviderConfiguration_FailsValidation(string scenario)
    {
        Dictionary<string, string?> settings = CreateValidSettings();
        switch (scenario)
        {
            case "missing-default":
                settings.Remove("RouterSettings:AgentProviders:DefaultProviderId");
                break;
            case "unknown-default":
                settings["RouterSettings:AgentProviders:DefaultProviderId"] = "missing";
                break;
            case "duplicate-provider":
                settings["RouterSettings:AgentProviders:Providers:1:Id"] = "self-engine";
                settings["RouterSettings:AgentProviders:Providers:1:Type"] = "Partner";
                break;
            case "missing-type":
                settings.Remove("RouterSettings:AgentProviders:Providers:0:Type");
                break;
        }

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRouterRuntime(configuration);
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<AgentProviderOptions>>().Value);
    }

    internal static Dictionary<string, string?> CreateValidSettings() => new()
    {
        ["RouterSettings:IntentRecognition:Enabled"] = "true",
        ["RouterSettings:IntentRecognition:FallbackAgentId"] = "general",
        ["RouterSettings:IntentRecognition:MinimumConfidence"] = "0.75",
        ["RouterSettings:AgentProviders:DefaultProviderId"] = "self-engine",
        ["RouterSettings:AgentProviders:Providers:0:Id"] = "self-engine",
        ["RouterSettings:AgentProviders:Providers:0:Type"] = "OpenAgentEngine",
        ["RouterSettings:AgentProviders:Providers:0:Settings:ChatPath"] = "/custom/chat"
    };
}
