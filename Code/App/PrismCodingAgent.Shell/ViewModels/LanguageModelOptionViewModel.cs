using System;
using PrismCodingAgent.CodingShell.Services.WorkTasks;
using AgentLib.Core.AgentApiManagers.LanguageModelProviders;

namespace PrismCodingAgent.CodingShell.ViewModels;

/// <summary>
/// 表示聊天界面中可选择的语言模型。
/// </summary>
public sealed class LanguageModelOptionViewModel
{
    internal LanguageModelOptionViewModel(ILanguageModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        DisplayName = CodingWorkTaskRuntime.GetModelName(model);
    }

    /// <summary>
    /// 获取用于界面展示的模型名称。
    /// </summary>
    public string DisplayName { get; }

    internal ILanguageModel Model { get; }
}
