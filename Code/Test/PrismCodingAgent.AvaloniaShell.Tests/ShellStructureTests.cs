using System.Globalization;
using PrismCodingAgent.CodingShell.Converters;
using PrismCodingAgent.CodingShell.ViewModels;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[TestClass]
public sealed class ShellStructureTests
{
    [TestMethod(DisplayName = "Shell 程序集不应引用 AgentLib.ChatRoom")]
    [Timeout(5000)]
    public void ShellAssemblyShouldNotReferenceAgentLibChatRoom()
    {
        string[] referencedAssemblies = typeof(MainViewModel).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name ?? string.Empty)
            .ToArray();

        CollectionAssert.DoesNotContain(referencedAssemblies, "AgentLib.ChatRoom");
    }

    [TestMethod(DisplayName = "基础聊天命令在真实应用服务接入前应保持禁用")]
    [Timeout(5000)]
    public void PlaceholderChatCommandsShouldRemainDisabled()
    {
        var viewModel = new ChatViewModel();

        Assert.IsFalse(viewModel.CanSend);
        Assert.IsFalse(viewModel.SendCommand.CanExecute(null));
        Assert.IsFalse(viewModel.CanCompressConversation);
        Assert.IsFalse(viewModel.CompressConversationCommand.CanExecute(null));
        Assert.IsFalse(viewModel.StopCommand.CanExecute(null));
    }

    [TestMethod(DisplayName = "聊天视图模型默认不应启用自动压缩")]
    [Timeout(5000)]
    public void ChatViewModelShouldDisableAutomaticCompressionByDefault()
    {
        var viewModel = new ChatViewModel();

        Assert.IsFalse(viewModel.RunOptions.EnableAutomaticCompression);
    }

    [TestMethod(DisplayName = "聊天视图模型应提供固定思考强度并默认使用模型设置")]
    [Timeout(5000)]
    public void ChatViewModelShouldProvideReasoningEffortsWithDefaultSelection()
    {
        var viewModel = new ChatViewModel();

        CollectionAssert.AreEqual(
            new string[] { Lang.Current.Chat.ReasoningEffort.Default, Lang.Current.Chat.ReasoningEffort.Low, Lang.Current.Chat.ReasoningEffort.Medium, Lang.Current.Chat.ReasoningEffort.High },
            viewModel.AvailableReasoningEfforts.Select(option => option.DisplayName).ToArray());
        Assert.IsNull(viewModel.SelectedReasoningEffort?.Value);
    }

    [TestMethod(DisplayName = "窗口标题应显示已提交的工作路径")]
    [Timeout(5000)]
    public void WorkspaceTitleShouldIncludeCommittedWorkspacePath()
    {
        var converter = new WorkspaceTitleConverter();

        object title = converter.Convert(
            [@"C:\Code\Demo", "修复窗口标题"],
            typeof(string),
            "CodingChatRoom 编程助手",
            CultureInfo.InvariantCulture);

        Assert.AreEqual(@"CodingChatRoom 编程助手 - C:\Code\Demo - 修复窗口标题", title);
    }

    [TestMethod(DisplayName = "未提交工作路径时窗口标题应只显示应用名称")]
    [Timeout(5000)]
    public void WorkspaceTitleShouldUseApplicationTitleWhenPathIsEmpty()
    {
        var converter = new WorkspaceTitleConverter();

        object title = converter.Convert(
            [null, null],
            typeof(string),
            "CodingChatRoom 编程助手",
            CultureInfo.InvariantCulture);

        Assert.AreEqual("CodingChatRoom 编程助手", title);
    }
}
