using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using AgentLib.Tools;
using PrismCodingAgent.CodingShell;
using PrismCodingAgent.CodingShell.Localizations;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.WpfShell.Tests;

[WpfTestClass]
public sealed class WpfWorkspaceChangesTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>从真实工作区记录器渲染长路径和展开后的差异，并通过界面按钮清空。</summary>
    [TestMethod]
    public async Task ExpandedWorkspaceChangesRendersLongPathAndInvokesClearAsync()
        => await WpfTestClassAttribute.RunUiAsync(async () =>
    {
        string root = Path.Combine(AppContext.BaseDirectory, "WorkspaceChangesData", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "ShellSettings.json"), JsonSerializer.Serialize(new
        {
            LanguageTag = Lang.Current.IetfLanguageTag, IsWindowsSandboxEnabled = false
        }));
        var window = (MainWindow)await ((App)Application.Current).OpenAsync(["--data-directory", root]);
        var model = (MainViewModel)window.DataContext;
        window.Closing += (_, args) => args.Cancel = false;
        using var screenshots = new WpfScreenshotSession(window, TestContext);
        try
        {
            const string fullPath = @"C:\Workspaces\PrismCodingAgent\src\WorkspaceChanges\FeatureAreas\PathPresentation\NestedComponents\GeneratedArtifacts\IntegrationScenarios\WorkspaceChangePreviews\AnotherLayerOfDirectories\WorkspaceChangesWithAnIntentionallyLongPath.xaml";
            const string addedText = "Example change";
            var recorder = GetRecorder(model.ActiveWorkTask);
            ((IWorkspaceFileChangeRecorder)recorder).RecordCreated(fullPath, addedText);

            var view = (ChatView)window.FindName("ChatComposer");
            var workspaceChanges = (UserControl)view.FindName("WorkspaceChangesPanel");
            var expander = (Expander)workspaceChanges.FindName("WorkspaceChangesExpander");
            var clear = (Button)workspaceChanges.FindName("ClearWorkspaceChangesButton");
            Assert.AreSame(model.ChatViewModel, workspaceChanges.DataContext);
            Assert.AreSame(view.FindResource(typeof(Button)), clear.Style);
            Assert.IsFalse(clear.IsVisible);
            await screenshots.CaptureSurfaceAsync(view, "workspace-changes-collapsed");
            expander.IsExpanded = true;
            await WpfInput.WaitAsync(() => model.ChatViewModel.ChangedFiles?.Count == 1, "Workspace change was not projected.");
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);

            var row = Descendants(expander).OfType<DeferredExpander>().Single();
            var header = (ToggleButton)row.Template.FindName("HeaderSite", row);
            TextBlock[] titles = Descendants(header).OfType<TextBlock>().ToArray();
            CollectionAssert.AreEqual(new[] { model.ChatViewModel.ChangedFiles!.Single().DisplayPath, fullPath },
                titles.Select(title => title.Text).ToArray());
            Assert.AreEqual(fullPath, row.ToolTip);
            Assert.IsLessThan(titles[0].FontSize, titles[1].FontSize);
            Assert.AreEqual(TextTrimming.CharacterEllipsis, titles[1].TextTrimming);
            TextBlock subtitle = titles[1];
            var untrimmed = new FormattedText(fullPath, CultureInfo.CurrentUICulture, subtitle.FlowDirection,
                new Typeface(subtitle.FontFamily, subtitle.FontStyle, subtitle.FontWeight, subtitle.FontStretch),
                subtitle.FontSize, subtitle.Foreground, VisualTreeHelper.GetDpi(subtitle).PixelsPerDip);
            Assert.IsLessThan(untrimmed.Width, subtitle.ActualWidth);
            Assert.IsGreaterThanOrEqualTo(titles.Sum(title => title.ActualHeight) + header.Padding.Top + header.Padding.Bottom - 1,
                header.ActualHeight);
            Assert.AreEqual(Lang.Current.ClearWorkspaceChangesText.ToString(), clear.Content?.ToString());
            Assert.AreSame(model.ChatViewModel.ClearWorkspaceChangesCommand, clear.Command);

            Assert.IsNull(row.Content);
            var headerPeer = new ToggleButtonAutomationPeer(header);
            ((IToggleProvider)headerPeer.GetPattern(PatternInterface.Toggle)).Toggle();
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            CollectionAssert.Contains(Descendants(row).OfType<TextBlock>()
                .Where(text => text.IsVisible).Select(text => text.Text).ToArray(), addedText);

            TestContext.WriteLine($"Workspace file path: {fullPath}");
            await screenshots.CaptureSurfaceAsync(view, "workspace-changes-expanded-single");

            row.IsExpanded = false;
            IWorkspaceFileChangeRecorder files = recorder;
            files.RecordModified(@"C:\Workspaces\PrismCodingAgent\Views\ChatView.xaml", [new FileTextChange("before", "after")]);
            files.RecordDeleted(@"C:\Workspaces\PrismCodingAgent\Styles\LegacyStyle.xaml", "Old style");
            await WpfInput.WaitAsync(() => model.ChatViewModel.ChangedFiles?.Count == 3, "Expected three changed files.");
            await screenshots.CaptureSurfaceAsync(view, "workspace-changes-expanded-multiple");

            var peer = new ButtonAutomationPeer(clear);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
            await WpfInput.WaitAsync(() => model.ChatViewModel.ChangedFiles?.Count == 0, "The clear button did not clear the list.");
            Assert.IsEmpty(recorder.GetSnapshot());
        }
        finally
        {
            window.Close();
            await model.DisposeAsync();
        }
    });

    private static WorkspaceFileChangeRecorder GetRecorder(WorkTaskItemViewModel task)
    {
        // The real runtime is internal; keep the access in the test rather than exposing it in production.
        object? runtime = typeof(WorkTaskItemViewModel).GetProperty("Runtime", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(task);
        Assert.IsNotNull(runtime);
        var agent = runtime.GetType().GetProperty("CodingAgent")?.GetValue(runtime);
        var recorder = agent?.GetType().GetProperty("FileChangeRecorder")?.GetValue(agent) as WorkspaceFileChangeRecorder;
        Assert.IsNotNull(recorder);
        return recorder;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
