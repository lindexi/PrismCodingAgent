using AgentLib.Core.AgentApiManagers.Contexts;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;
using PrismCodingAgent.CodingShell.Infrastructure;
using PrismCodingAgent.CodingShell.Services.Settings;
using PrismCodingAgent.CodingShell.ViewModels;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class DeepSeekSettingsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(null, "https://api.deepseek.com/v1", "official-key")]
    [DataRow("explicit-key", "https://api.deepseek.com/v1", "explicit-key")]
    [DataRow(null, "https://third-party.example/v1", null)]
    public async Task WhenLoadingSettingsThenOnlyOfficialServiceCanFillMissingKey(string? savedKey, string endpoint, string? expected)
    {
        await using var app = await CreateApplicationAsync();
        await app.SaveSettingsAsync(Configuration(endpoint), new PrismCodingAgentShellSettings { DeepSeekApiKey = savedKey, LanguageTag = Lang.Current.IetfLanguageTag });
        using var viewModel = new SettingsViewModel(app, static () => { });

        await viewModel.LoadAsync();

        Assert.AreEqual(expected, viewModel.DeepSeekApiKey);
    }

    [TestMethod]
    [DataRow(" explicit-key ", "explicit-key")]
    [DataRow(null, "official-key")]
    [DataRow(" ", "official-key")]
    public async Task WhenSavingKeyThenNewViewModelLoadsPersistedResolvedKey(string? input, string expected)
    {
        await using var app = await CreateApplicationAsync();
        await app.SaveSettingsAsync(Configuration("https://api.deepseek.com/v1"), new PrismCodingAgentShellSettings { LanguageTag = Lang.Current.IetfLanguageTag });
        using var viewModel = new SettingsViewModel(app, static () => { });
        await viewModel.LoadAsync();
        viewModel.DeepSeekApiKey = input;

        await ((SimpleAsyncCommand)viewModel.SaveCommand).ExecuteAsync();
        using var reloaded = new SettingsViewModel(app, static () => { });
        await reloaded.LoadAsync();

        Assert.AreEqual(expected, reloaded.DeepSeekApiKey);
    }

    [TestMethod]
    public async Task WhenSavingExplicitKeyThenShellSettingsFileContainsKey()
    {
        await using var app = await CreateApplicationAsync();
        var service = app.Settings;
        using var viewModel = new SettingsViewModel(app, static () => { });
        await viewModel.LoadAsync();
        viewModel.LanguageTag = Lang.Current.IetfLanguageTag;
        viewModel.DeepSeekApiKey = "persisted-key";

        await ((SimpleAsyncCommand)viewModel.SaveCommand).ExecuteAsync();

        Assert.AreEqual("persisted-key", (await service.LoadShellSettingsAsync()).DeepSeekApiKey);
    }

    [TestMethod]
    public void WhenKeyChangesThenBindingIsNotified()
    {
        var viewModel = new SettingsViewModel();
        var notifications = new List<string?>();
        viewModel.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        viewModel.DeepSeekApiKey = "new-key";

        CollectionAssert.Contains(notifications, nameof(SettingsViewModel.DeepSeekApiKey));
    }

    [TestMethod]
    public async Task WhenSavingAutomaticKeyThenProviderChangesStillUpdateIt()
    {
        await using var app = await CreateApplicationAsync();
        await app.SaveSettingsAsync(Configuration("https://api.deepseek.com/v1"), new PrismCodingAgentShellSettings { LanguageTag = Lang.Current.IetfLanguageTag });
        using var settings = new SettingsViewModel(app, static () => { });
        await settings.LoadAsync();
        await ((SimpleAsyncCommand)settings.SaveCommand).ExecuteAsync();
        settings.Providers[0].ApiKey = "updated-test-key";
        Assert.AreEqual("updated-test-key", settings.DeepSeekApiKey);
    }

    private Task<CodingAgentApplication> CreateApplicationAsync()
    {
        string root = Path.Join(Path.GetTempPath(), "PrismDeepSeekTests", Guid.NewGuid().ToString("N"));
        TestContext.WriteLine(root);
        return WorkTaskTestHost.OpenAsync(CodingChatRoomPaths.Create(root));
    }

    private static AgentApiManagerConfiguration Configuration(string endpoint) => new()
    {
        OpenAIConfigurationList = [new OpenAIProtocolLanguageModelConfiguration(endpoint, "official-key")
        {
            ModelDefinitions = [new ModelDefinition { Provider = "test", ModelName = "deepseek-chat" }],
        }],
    };
}
