using System.Net;

namespace AgentLib.Coding.Tests;

[TestClass]
public sealed class DownloadCommandTests
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private const string Url = "https://example.com/report.pdf?signature=secret";

    [TestMethod]
    public async Task DuplicateDownloadReportsConflict()
    {
        using var client = new HttpClient(new Handler());
        var command = new DownloadCommand(_root, client);
        await command.RunAsync(new[] { "download", Url }, _root, default);
        var result = await command.RunAsync(new[] { "download", Url }, _root, default);

        StringAssert.Contains(result, "目标文件已存在：report.pdf");
    }

    [TestMethod]
    public async Task OverwriteReplacesDefaultFile()
    {
        using var client = new HttpClient(new Handler());
        var path = Path.Combine(_root, "report.pdf");
        await File.WriteAllTextAsync(path, "original");
        await new DownloadCommand(_root, client).RunAsync(new[] { "download", Url, "--overwrite" }, _root, default);

        Assert.AreEqual("content", await File.ReadAllTextAsync(path));
    }

    [TestMethod]
    public async Task DownloadUsesSelectedWorkingDirectory()
    {
        using var client = new HttpClient(new Handler());
        var directory = Directory.CreateDirectory(Path.Combine(_root, "Docs"));
        await new DownloadCommand(_root, client).RunAsync(new[] { "download", Url }, directory.FullName, default);

        Assert.AreEqual("content", await File.ReadAllTextAsync(Path.Combine(directory.FullName, "report.pdf")));
    }

    [TestMethod]
    [DataRow(false, "original")]
    [DataRow(true, "content")]
    public async Task ExplicitOutputRequiresOverwrite(bool overwrite, string expected)
    {
        using var client = new HttpClient(new Handler());
        var command = new DownloadCommand(_root, client);
        var path = Path.Combine(_root, "file.pdf");
        await File.WriteAllTextAsync(path, "original");
        string[] args = overwrite ? ["download", Url, "-o", "file.pdf", "--overwrite"] : ["download", Url, "-o", "file.pdf"];
        await command.RunAsync(args, _root, default);

        Assert.AreEqual(expected, await File.ReadAllTextAsync(path));
    }

    [TestMethod]
    public async Task AllowsOutputOutsideWorkspace()
    {
        using var client = new HttpClient(new Handler());
        string workspace = Directory.CreateDirectory(Path.Combine(_root, "workspace")).FullName;
        await new DownloadCommand(workspace, client).RunAsync(new[] { "download", Url, "--output", "../outside.pdf" }, workspace, default);

        Assert.AreEqual("content", await File.ReadAllTextAsync(Path.Combine(_root, "outside.pdf")));
    }

    [TestMethod]
    public async Task ReportsRedirectNotFollowedByHttpClient()
    {
        using var client = new HttpClient(new Handler(HttpStatusCode.Redirect));
        var result = await new DownloadCommand(_root, client).RunAsync(new[] { "download", Url }, _root, default);
        StringAssert.Contains(result, "HTTP 302");
    }

    [TestMethod]
    [DataRow("http://localhost/report.pdf")]
    [DataRow("http://192.168.1.1/report.pdf")]
    public async Task LocalUrlsArePassedToHttpClient(string url)
    {
        using var client = new HttpClient(new Handler());
        await new DownloadCommand(_root, client).RunAsync(new[] { "download", url }, _root, default);
        Assert.AreEqual("content", await File.ReadAllTextAsync(Path.Combine(_root, "report.pdf")));
    }

    [TestMethod]
    public async Task ExistingExplicitOutputIsReportedBeforeNetworkRequest()
    {
        using var client = new HttpClient(new Handler(HttpStatusCode.NotFound));
        await File.WriteAllTextAsync(Path.Combine(_root, "existing.pdf"), "original");
        var result = await new DownloadCommand(_root, client).RunAsync(new[] { "download", Url, "-o", "existing.pdf" }, _root, default);
        StringAssert.Contains(result, "目标文件已存在");
    }

    [TestMethod]
    public async Task MissingFileNameUsesStableDefault()
    {
        using var client = new HttpClient(new Handler());
        await new DownloadCommand(_root, client).RunAsync(new[] { "download", "https://example.com/" }, _root, default);
        Assert.AreEqual("content", await File.ReadAllTextAsync(Path.Combine(_root, "download.bin")));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("abc")]
    [DataRow("2147483647")]
    public async Task RejectsInvalidTimeout(string seconds)
    {
        using var client = new HttpClient(new Handler());
        var result = await new DownloadCommand(_root, client).RunAsync(new[] { "download", Url, "--timeout", seconds }, _root, default);
        StringAssert.Contains(result, "参数错误");
    }

    [TestMethod]
    public async Task TimeoutCancelsSlowRequest()
    {
        using var client = new HttpClient(new SlowHandler());
        var result = await new DownloadCommand(_root, client).RunAsync(new[] { "download", Url, "--timeout", "1" }, _root, default);
        StringAssert.Contains(result, "超时");
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class Handler(HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                RequestMessage = request,
                Headers = { Location = new Uri("https://localhost/test") },
                Content = new StringContent("content"),
            });
    }
}
