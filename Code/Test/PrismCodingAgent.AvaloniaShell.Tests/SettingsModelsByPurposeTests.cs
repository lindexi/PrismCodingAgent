using AgentLib.Core.AgentApiManagers.Contexts;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using Microsoft.Extensions.AI;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.ViewModels;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class SettingsModelsByPurposeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task WhenSavingOtherSettingsThenLoadedPurposeMappingsPersistAsync()
    {
        await using var app = await CreateApplicationAsync();
        var service = app.Settings;
        var mappings = new Dictionary<string, PurposeModelConfiguration>
        {
            ["summary"] = new("test/model-a", ReasoningEffort.Low),
            ["custom-purpose"] = new("other/model-b"),
        };
        await app.SaveSettingsAsync(Configuration(mappings), ShellSettings());
        using var viewModel = new SettingsViewModel(app, static () => { });
        await viewModel.LoadAsync();
        viewModel.BypassProxyOnLocal = false;
        viewModel.Providers[0].ApiKey = "updated-key";

        await ((SimpleAsyncCommand)viewModel.SaveCommand).ExecuteAsync();
        Assert.IsFalse(viewModel.IsStatusError, viewModel.StatusMessage);
        using var reloaded = new SettingsViewModel(app, static () => { });
        await reloaded.LoadAsync();
        await ((SimpleAsyncCommand)reloaded.SaveCommand).ExecuteAsync();
        Assert.IsFalse(reloaded.IsStatusError, reloaded.StatusMessage);

        CollectionAssert.AreEquivalent(mappings.ToArray(),
            (await service.LoadAsync()).ModelConfiguration?.ModelsByPurpose?.ToArray());
    }

    [TestMethod]
    public async Task WhenSavingEmptyPurposeMappingsThenEmptyDictionaryPersistsAsync()
    {
        await using var app = await CreateApplicationAsync();
        var service = app.Settings;
        await app.SaveSettingsAsync(Configuration(new Dictionary<string, PurposeModelConfiguration>()), ShellSettings());
        using var viewModel = new SettingsViewModel(app, static () => { });
        await viewModel.LoadAsync();

        await ((SimpleAsyncCommand)viewModel.SaveCommand).ExecuteAsync();
        Assert.IsFalse(viewModel.IsStatusError, viewModel.StatusMessage);

        Assert.AreEqual(0, (await service.LoadAsync()).ModelConfiguration?.ModelsByPurpose?.Count);
    }

    [TestMethod]
    public async Task WhenSavingLegacyConfigurationThenPurposeMappingsRemainNullAsync()
    {
        await using var app = await CreateApplicationAsync();
        var service = app.Settings;
        await app.SaveSettingsAsync(Configuration(null), ShellSettings());
        using var viewModel = new SettingsViewModel(app, static () => { });
        await viewModel.LoadAsync();

        await ((SimpleAsyncCommand)viewModel.SaveCommand).ExecuteAsync();
        Assert.IsFalse(viewModel.IsStatusError, viewModel.StatusMessage);

        Assert.IsNull((await service.LoadAsync()).ModelConfiguration?.ModelsByPurpose);
    }

    [TestMethod]
    [DataRow("test/model-a")]
    [DataRow(null)]
    public async Task WhenReloadingConfigurationThenLatestPurposeMappingsReplacePreviousMappingsAsync(string? model)
    {
        await using var app = await CreateApplicationAsync();
        var service = app.Settings;
        await app.SaveSettingsAsync(Configuration(new Dictionary<string, PurposeModelConfiguration> { ["summary"] = new("test/old-model") }), ShellSettings());
        using var viewModel = new SettingsViewModel(app, static () => { });
        await viewModel.LoadAsync();
        IReadOnlyDictionary<string, PurposeModelConfiguration>? mappings = model is null
            ? null
            : new Dictionary<string, PurposeModelConfiguration> { ["summary"] = new(model) };
        await service.SaveAsync(Configuration(mappings), ShellSettings());
        await viewModel.LoadAsync();

        await ((SimpleAsyncCommand)viewModel.SaveCommand).ExecuteAsync();
        Assert.IsFalse(viewModel.IsStatusError, viewModel.StatusMessage);

        CollectionAssert.AreEquivalent(mappings?.ToArray(),
            (await service.LoadAsync()).ModelConfiguration?.ModelsByPurpose?.ToArray());
    }

    private Task<CodingAgentApplication> CreateApplicationAsync()
    {
        string root = Path.Join(Path.GetTempPath(), "PrismPurposeMappingTests", Guid.NewGuid().ToString("N"));
        TestContext.WriteLine(root);
        return WorkTaskTestHost.OpenAsync(CodingChatRoomPaths.Create(root));
    }

    private static PrismCodingAgentShellSettings ShellSettings() => new() { LanguageTag = Lang.Current.IetfLanguageTag };

    private static AgentApiManagerConfiguration Configuration(IReadOnlyDictionary<string, PurposeModelConfiguration>? mappings) => new()
    {
        PrimaryModel = "test/model-a",
        ModelsByPurpose = mappings,
        OpenAIConfigurationList = [new OpenAIProtocolLanguageModelConfiguration("https://purpose-mapping.invalid/v1", "test-key")
        {
            ModelDefinitions =
            [
                new ModelDefinition { Provider = "test", ModelName = "model-a" },
                new ModelDefinition { Provider = "test", ModelName = "old-model" },
                new ModelDefinition { Provider = "other", ModelName = "model-b" },
            ],
        }],
    };
}
