using AgentLib.Model;
using AgentLib.Tools;

using Microsoft.Extensions.AI;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class CodingWorkspaceCacheTests
{
    [TestMethod(DisplayName = "工作区缓存应装配文件、Roslyn、CLI 和内容工具")]
    [Timeout(15000)]
    public async Task CreateShouldComposeWorkspaceTools()
    {
        string workspacePath = CreateTestDirectory();
        string invalidLanguageServerPath = CreateInvalidLanguageServerFile(workspacePath);

        await using CodingWorkspaceCache cache = CodingWorkspaceCache.Create(
            workspacePath,
            invalidLanguageServerPath);
        string[] names = cache.Tools.Select(tool => tool.Name).ToArray();

        CollectionAssert.Contains(names, "code_search");
        CollectionAssert.Contains(names, nameof(WorkspaceToolProvider.ListDirectory));
        CollectionAssert.Contains(names, "run_build");
        CollectionAssert.DoesNotContain(names, "RunDotNetRun");
        CollectionAssert.Contains(names, "ListDotNetApi");
        CollectionAssert.Contains(names, "load_image");
    }

    [TestMethod(DisplayName = "Language Server 启动失败时符号工具应返回可读错误")]
    [Timeout(15000)]
    public async Task CodeSearchWhenLanguageServerCannotStartShouldReturnError()
    {
        string workspacePath = CreateTestDirectory();
        string invalidLanguageServerPath = CreateInvalidLanguageServerFile(workspacePath);
        await using CodingWorkspaceCache cache = CodingWorkspaceCache.Create(
            workspacePath,
            invalidLanguageServerPath);
        AIFunction codeSearch = cache.Tools.OfType<AIFunction>().Single(tool => tool.Name == "code_search");

        object? result = await codeSearch.InvokeAsync(new AIFunctionArguments
        {
            ["searchQueries"] = new[] { "Sample" },
        });

        StringAssert.Contains(result?.ToString(), "roslyn_language_server_unavailable");
    }

    [TestMethod(DisplayName = "没有活动 Language Server 时停止应返回 false")]
    public async Task StopLanguageServerWhenUnavailableShouldReturnFalse()
    {
        string workspacePath = CreateTestDirectory();
        string invalidLanguageServerPath = CreateInvalidLanguageServerFile(workspacePath);
        await using CodingWorkspaceCache cache = CodingWorkspaceCache.Create(
            workspacePath,
            invalidLanguageServerPath);

        bool stopped = await cache.StopLanguageServerAsync();

        Assert.IsFalse(stopped);
    }

    [TestMethod(DisplayName = "附加工具更新后各轮应保留独立工具和展示规则快照")]
    public async Task CreateRunContextWithAdditionalToolsShouldKeepIndependentSnapshots()
    {
        string workspacePath = CreateTestDirectory();
        ToolRegistration cachedRegistration = new(AIFunctionFactory.Create(() => "cached", "cached_tool"));
        await using var cache = new CodingWorkspaceCache(workspacePath, [cachedRegistration]);
        ToolRegistration firstRegistration = new(
            AIFunctionFactory.Create(() => "first", "dynamic_tool"),
            _ => new ToolCallPresentation("first", null));
        ToolRegistration secondRegistration = new(
            AIFunctionFactory.Create(() => "second", "dynamic_tool"),
            _ => new ToolCallPresentation("second", null));
        ToolRegistration[] additionalRegistrations = [firstRegistration];

        CodingRunWorkspaceContext first = cache.CreateRunContext(additionalRegistrations);
        additionalRegistrations[0] = secondRegistration;
        CodingRunWorkspaceContext second = cache.CreateRunContext(additionalRegistrations);
        CodingRunWorkspaceContext withoutAdditionalTools = cache.CreateRunContext([]);
        var call = new FunctionCallContent("call", "dynamic_tool");

        Assert.AreSame(firstRegistration.Tool, first.Tools.Single(tool => tool.Name == "dynamic_tool"));
        Assert.AreSame(secondRegistration.Tool, second.Tools.Single(tool => tool.Name == "dynamic_tool"));
        Assert.AreSame(firstRegistration, first.ToolRegistrations.Single(registration => registration.Tool.Name == "dynamic_tool"));
        Assert.AreEqual("first", first.ToolRegistrationRegistry.CreatePresentation(call)?.PrimaryText);
        Assert.AreEqual("second", second.ToolRegistrationRegistry.CreatePresentation(call)?.PrimaryText);
        Assert.AreSame(cachedRegistration.Tool, first.Tools.Single(tool => tool.Name == "cached_tool"));
        Assert.AreSame(cachedRegistration.Tool, second.Tools.Single(tool => tool.Name == "cached_tool"));
        Assert.AreSame(cache.Tools, withoutAdditionalTools.Tools);
        Assert.AreSame(cache.ToolRegistrationRegistry, withoutAdditionalTools.ToolRegistrationRegistry);
        Assert.IsNull(withoutAdditionalTools.ToolRegistrationRegistry.CreatePresentation(call));
        CollectionAssert.DoesNotContain(cache.Tools.Select(tool => tool.Name).ToArray(), "dynamic_tool");
    }

    [TestMethod(DisplayName = "派生上下文添加工具不应修改缓存的基础上下文")]
    public async Task WithToolShouldNotModifyCachedContext()
    {
        string workspacePath = CreateTestDirectory();
        ToolRegistration cachedRegistration = new(AIFunctionFactory.Create(() => "cached", "cached_tool"));
        await using var cache = new CodingWorkspaceCache(workspacePath, [cachedRegistration]);
        ToolRegistration childRegistration = new(AIFunctionFactory.Create(() => "child", "child_tool"));
        CodingRunWorkspaceContext original = cache.CreateRunContext([]);

        CodingRunWorkspaceContext child = original.WithTool(childRegistration);
        CodingRunWorkspaceContext next = cache.CreateRunContext([]);
        var call = new FunctionCallContent("call", "child_tool");

        Assert.AreSame(childRegistration.Tool, child.Tools.Single(tool => tool.Name == "child_tool"));
        Assert.IsNotNull(child.ToolRegistrationRegistry.CreatePresentation(call));
        Assert.IsNull(original.ToolRegistrationRegistry.CreatePresentation(call));
        Assert.AreSame(original.Tools, next.Tools);
        CollectionAssert.DoesNotContain(next.Tools.Select(tool => tool.Name).ToArray(), "child_tool");
    }

    [TestMethod(DisplayName = "dotnet run 开关变化不应污染已有上下文或基础缓存")]
    public async Task CreateRunContextWhenDotNetRunIsToggledShouldKeepIndependentSnapshots()
    {
        string workspacePath = CreateTestDirectory();
        string invalidLanguageServerPath = CreateInvalidLanguageServerFile(workspacePath);
        await using CodingWorkspaceCache cache = CodingWorkspaceCache.Create(workspacePath, invalidLanguageServerPath);

        CodingRunWorkspaceContext before = cache.CreateRunContext([]);
        CodingRunWorkspaceContext enabled = cache.CreateRunContext([], enableDotNetRun: true);
        CodingRunWorkspaceContext after = cache.CreateRunContext([]);
        var call = new FunctionCallContent("call", "RunDotNetRun");

        CollectionAssert.Contains(enabled.Tools.Select(tool => tool.Name).ToArray(), "RunDotNetRun");
        CollectionAssert.DoesNotContain(before.Tools.Select(tool => tool.Name).ToArray(), "RunDotNetRun");
        CollectionAssert.DoesNotContain(after.Tools.Select(tool => tool.Name).ToArray(), "RunDotNetRun");
        Assert.IsNotNull(enabled.ToolRegistrationRegistry.CreatePresentation(call));
        Assert.IsNull(before.ToolRegistrationRegistry.CreatePresentation(call));
        Assert.IsNull(after.ToolRegistrationRegistry.CreatePresentation(call));
        Assert.AreSame(before.Tools, after.Tools);
        Assert.AreSame(before.ToolRegistrationRegistry, after.ToolRegistrationRegistry);
    }

    [TestMethod(DisplayName = "释放工作区缓存应释放其拥有的资源一次")]
    public async Task DisposeAsyncShouldDisposeOwnedResource()
    {
        string workspacePath = CreateTestDirectory();
        var resource = new TrackingAsyncDisposable();
        var cache = new CodingWorkspaceCache(workspacePath, [], resource);

        await cache.DisposeAsync();
        await cache.DisposeAsync();

        Assert.AreEqual(1, resource.DisposeCount);
    }

    [TestMethod(DisplayName = "工作区文件工具默认应排除构建输出目录")]
    [Timeout(15000)]
    public async Task ListDirectoryShouldExcludeBuildOutputDirectories()
    {
        string workspacePath = CreateTestDirectory();
        Directory.CreateDirectory(Path.Join(workspacePath, "bin"));
        Directory.CreateDirectory(Path.Join(workspacePath, "obj"));
        await File.WriteAllTextAsync(Path.Join(workspacePath, "bin", "binary.txt"), "bin-content");
        await File.WriteAllTextAsync(Path.Join(workspacePath, "source.txt"), "source-content");
        string invalidLanguageServerPath = CreateInvalidLanguageServerFile(workspacePath);
        await using CodingWorkspaceCache cache = CodingWorkspaceCache.Create(
            workspacePath,
            invalidLanguageServerPath);
        AIFunction listDirectory = cache.Tools.OfType<AIFunction>()
            .Single(tool => tool.Name == nameof(WorkspaceToolProvider.ListDirectory));

        object? result = await listDirectory.InvokeAsync(new AIFunctionArguments
        {
            ["recursive"] = true,
        });
        string resultText = result?.ToString() ?? string.Empty;

        StringAssert.Contains(resultText, "source.txt");
        Assert.IsFalse(resultText.Contains("binary.txt", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class TrackingAsyncDisposable : IAsyncDisposable
    {
        public int DisposeCount { get; private set; }

        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            return default;
        }
    }

    private static string CreateInvalidLanguageServerFile(string workspacePath)
    {
        string filePath = Path.Join(workspacePath, "invalid-language-server.txt");
        File.WriteAllText(filePath, "not an executable");
        return filePath;
    }

    private static string CreateTestDirectory()
    {
        string testRoot = Path.Join(
            AppContext.BaseDirectory,
            nameof(CodingWorkspaceCacheTests),
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);
        return testRoot;
    }
}
