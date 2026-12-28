using System.ComponentModel;
using AgentLib.Coding.SubAgents;
using AgentLib.Core;
using AgentLib.Logging;
using AgentLib.Model;
using AgentLib.Tools;
using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tools;

internal sealed class CodingSubAgentTools
(
    CodingAgent agent,
    CodingRunContext parentContext,
    CodingWorkspaceCache? workspaceCache,
    IReadOnlyList<string> prompts
)
{
    private const string CodingToolName = "InvokeCodingSubAgent";
    private const string ThinkingToolName = "InvokeThinkingSubAgent";
    private readonly CodingChatRunOptions _options = parentContext.Options;

    internal ToolRegistration CreateCodingRegistration() => new(
        AIFunctionFactory.Create(InvokeCodingSubAgentAsync, CodingToolName), CreatePresentation);

    internal ToolRegistration CreateThinkingRegistration() => new(
        AIFunctionFactory.Create(InvokeThinkingSubAgentAsync, ThinkingToolName), CreatePresentation);

    private static ToolCallPresentation CreatePresentation(IDictionary<string, object?> arguments) =>
        new(ToolCallPresentationFactory.GetString(arguments, "name"), null);

    [Description("执行编程任务并返回提交的结果。")]
    private Task<string> InvokeCodingSubAgentAsync
    (
        [Description("子智能体名称。使用已有名称继续其上下文，使用新名称开始独立对话。")]
        string? name,
        [Description("本次编程任务提示词。")] string prompt,
        [Description("提供给编程子智能体的图片文件路径列表。可以传绝对路径；相对路径以代码工作区为基准。")]
        string[]? imageFilePaths = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!_options.EnableCodingSubAgent)
        {
            return Task.FromResult($"{CodingToolName} 已在当前对话运行设置中禁用，无法委托编程子智能体。");
        }

        return InvokeSubAgentAsync(CodingModelPurposes.CodeWriting, prompts, name, prompt, imageFilePaths,
            cancellationToken);
    }

    [Description("分析问题、比较方案或评估风险并返回结论，不负责实施变更。")]
    private Task<string> InvokeThinkingSubAgentAsync
    (
        [Description("子智能体名称。使用已有名称继续其上下文，使用新名称开始独立对话。")]
        string? name,
        [Description("本次分析任务提示词。")] string prompt,
        [Description("提供给思考子智能体的图片文件路径列表。可以传绝对路径；相对路径以代码工作区为基准。")]
        string[]? imageFilePaths = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!_options.EnableThinkingSubAgent)
        {
            return Task.FromResult($"{ThinkingToolName} 已在当前对话运行设置中禁用，无法委托思考子智能体。");
        }

        IReadOnlyList<string> thinkingPrompts =
        [
            """
            你是主智能体的思考者，担任技术分析顾问。你负责分析问题、权衡方案和解释故障，不承担执行型的体力活。你可以只读查阅已有材料，但不承担开发任务，不编写代码（包括验证代码），不修改工作区，也不自行派遣其他智能体。

            只要对主智能体的委托有任何不明白的地方，就立即停止分析，调用 `ReturnOutputToParent` 向主智能体提出具体问题，并结束本轮任务。例如，委托中有你不理解的内部术语、简称，或提及了未提供的上下文，就指出具体是哪一处，请主智能体解释。不要猜测其含义，也不要按假定的解释继续查证或给出结论。

            可以审查方案、设计和实施计划，也可以为核对现状或解释具体故障而定向只读查阅源码或 diff。如果委托要求对实际实现给出代码审查意见（例如评价改动是否正确，或检查改动是否引入缺陷），拒绝这项工作并简述职责边界。若委托只要求代码审查，通过 `ReturnOutputToParent` 提交拒绝说明并结束本轮；若还包含可独立回答的分析问题，继续处理，并在提交结果时一并说明拒绝范围。

            理解委托后，定向查阅与问题直接相关的实现、调用方或测试，指出支撑判断的文件和符号。若需要大范围探索，例如跨多个模块梳理尚不明确的调用关系，就停止扩大搜索。调用 `ReturnOutputToParent` 返回已有发现和仍待查明的问题，请主智能体协助探索并回传相关材料，结束本轮。

            若结论还需要验证，不要自行执行验证。调用 `ReturnOutputToParent` 说明待验证的问题、最合适的验证方式，以及需要观察什么结果。请主智能体自行验证，或派遣编程子智能体完成所需的开发与验证，再将实际结果回传给你。提交请求后结束本轮，收到结果后再继续分析，不把预期结果当作事实。

            给出结论时先直接回答问题，再列出足以复核的关键依据。排查故障时，说明哪些证据能区分可能的原因；比较方案时，说明本次约束下哪项取舍决定了推荐。简单问题直接简答，不必凑齐方案、风险或行动清单。
            """,
        ];
        return InvokeSubAgentAsync(ModelPurposes.Reasoning, thinkingPrompts, name, prompt, imageFilePaths,
            cancellationToken);
    }

    private async Task<string> InvokeSubAgentAsync(string modelPurpose, IReadOnlyList<string> systemPrompts,
        string? name, string prompt, string[]? imageFilePaths, CancellationToken cancellationToken)
    {
        try
        {
            return await RunSubAgentAsync(modelPurpose, systemPrompts, name, prompt, imageFilePaths, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // 工具框架会将异常转换为模型可见的通用失败结果。
            var session = parentContext.Session;
            var call = FunctionInvokingChatClient.CurrentContext?.CallContent;
            await session.Logger.TryLogDiagnosticAsync("[CodingSubAgentTools][Invoke]",
                $"SessionId={session.SessionId:N}; ToolName={call?.Name}; CallId={call?.CallId}; AgentName={name}; ModelPurpose={modelPurpose}", error)
                .ConfigureAwait(false);
            throw;
        }
    }

    private async Task<string> RunSubAgentAsync(string modelPurpose, IReadOnlyList<string> systemPrompts,
        string? name, string prompt, string[]? imageFilePaths, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FunctionCallContent callContent = (FunctionInvokingChatClient.CurrentContext
            ?? throw new InvalidOperationException("子智能体委托必须在模型工具调用中执行。")).CallContent;
        List<AIContent> contents = [new TextContent(prompt)];
        foreach (string filePath in imageFilePaths ?? [])
        {
            contents.Add(await CodingWorkspaceContentTools.LoadImageContentAsync(
                filePath, parentContext.WorkspacePath, cancellationToken).ConfigureAwait(false));
        }

        ReasoningEffort? effort = null;
        var model = parentContext.ModelResolver?.ResolveModel(modelPurpose, out effort);
        IChatClient childClient = model is not null
            ? await model.GetChatClientAsync().ConfigureAwait(false)
            : parentContext.ChatClient;
        cancellationToken.ThrowIfCancellationRequested();
        string? modelName = model?.ModelDefinition.ModelName;
        if (string.IsNullOrWhiteSpace(modelName))
        {
            modelName = childClient.GetService<ChatClientMetadata>()?.DefaultModelId ?? model?.ModelDefinition.ModelId;
        }

        var childMessage = CopilotChatMessage.CreateAssistant(string.Empty, isPresetInfo: false);
        await parentContext.InvokeOutputAsync(() =>
        {
            parentContext.Output.ClearPlaceholder();
            parentContext.Output.CreateToolItem(callContent,
                new ToolCallPresentation(name, string.IsNullOrWhiteSpace(modelName) ? null : modelName)).Details = childMessage;
        }).ConfigureAwait(false);
        var submission = new GeneratedTextSubmissionTool();
        var subSession = await CodingSubAgentSessions.GetOrCreateSessionAsync(
            parentContext.Session, modelPurpose, name, cancellationToken).ConfigureAwait(false);

        var option = _options with { };
        if (model is not null)
        {
            option.ReasoningEffort = effort;
        }

        CodingToolContext childToolContext = parentContext.ToolContext with
        {
            Session = subSession,
            Application = null,
            Options = option,
        };
        var context = new CodingRunContext(childToolContext, childClient, childMessage)
        {
            ModelResolver = parentContext.ModelResolver,
        };
        CodingRunWorkspaceContext childTools = agent.CreateRunWorkspaceContext(workspaceCache, context)
            .WithTool(new ToolRegistration(submission.CreateTool("ReturnOutputToParent", "提交最终结果文本。")));
        IReadOnlyList<string> childPrompts = [.. systemPrompts, "最终结果必须通过 `ReturnOutputToParent` 提交"];
        ICodingAgentRunResult run = await agent.RunAsync(context, contents, childTools,
            childPrompts, cancellationToken).ConfigureAwait(false);
        await run.CompletionTask.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!submission.HasSubmittedText)
        {
            run = await agent.RunAsync(context, [new TextContent("要求调用 ReturnOutputToParent 方法")],
                childTools, childPrompts, cancellationToken).ConfigureAwait(false);
            await run.CompletionTask.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (!submission.HasSubmittedText)
        {
            submission.SubmitText("子智能体没有返回任何内容");
        }

        return submission.SubmittedText ?? string.Empty;
    }

}