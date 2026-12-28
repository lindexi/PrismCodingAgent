using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using AgentLib.Core.AgentApiManagers.Contexts;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;

namespace PrismCodingAgent.CodingShell.ViewModels;

public sealed class ProviderSettingsViewModel : ViewModelBase
{
    private string _endPoint = string.Empty;
    private string _apiKey = string.Empty;

    public ProviderSettingsViewModel()
    {
        AddModelCommand = new SimpleCommand(AddModel);
        RemoveModelCommand = new SimpleCommand<ModelSettingsViewModel>(RemoveModel);
    }

    internal event EventHandler? ConnectionChanged;

    public string EndPoint
    {
        get => _endPoint;
        set { if (SetField(ref _endPoint, value)) ConnectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    public string ApiKey
    {
        get => _apiKey;
        set { if (SetField(ref _apiKey, value)) ConnectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    public ObservableCollection<ModelSettingsViewModel> Models { get; } = [];

    public ICommand AddModelCommand { get; }

    public ICommand RemoveModelCommand { get; }

    internal OpenAIProtocolLanguageModelConfiguration ToConfiguration()
    {
        return new OpenAIProtocolLanguageModelConfiguration(EndPoint, ApiKey)
        {
            ModelDefinitions = Models.Where(model => !string.IsNullOrWhiteSpace(model.ModelName))
                .Select(model => model.ToDefinition()).ToArray(),
        };
    }

    internal static ProviderSettingsViewModel FromConfiguration(OpenAIProtocolLanguageModelConfiguration configuration)
    {
        var viewModel = new ProviderSettingsViewModel
        {
            EndPoint = configuration.EndPoint,
            ApiKey = configuration.Key,
        };

        if (configuration.ModelDefinitions is { } definitions)
        {
            foreach (ModelDefinition definition in definitions)
            {
                viewModel.Models.Add(ModelSettingsViewModel.FromDefinition(definition));
            }
        }

        return viewModel;
    }

    private void AddModel() => Models.Add(new ModelSettingsViewModel());

    private void RemoveModel(ModelSettingsViewModel? model)
    {
        if (model is not null)
        {
            Models.Remove(model);
        }
    }
}