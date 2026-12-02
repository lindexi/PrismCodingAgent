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

    /// <summary>验证真实鼠标在移动的标题上拖动时，列表高度仍按窗口坐标变化。</summary>
    [TestMethod]
    public async Task WorkspaceChangesResizeGripFollowsMouseAndLeavesComposerVisibleAsync()
        => await WpfTestClassAttribute.RunUiAsync(async () =>
    {
        string root = Path.Combine(AppContext.BaseDirectory, "WorkspaceChangesData", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "ShellSettings.json"), JsonSerializer.Serialize(new
        {
            LanguageTag = Lang.Current.IetfLanguageTag, IsWindowsSandboxEnabled = false
        }));
        await File.WriteAllTextAsync(Path.Combine(root, "AgentConfiguration.json"),
            """{"PrimaryModel":"Offline resize model","OpenAIConfigurationList":[{"EndPoint":"http://127.0.0.1:1/v1","Key":"offline-test","ModelDefinitions":[{"ModelName":"Offline resize model","ModelId":"offline-resize","Provider":"openai"}]}]}""");
        var window = (MainWindow)await ((App)Application.Current).OpenAsync(["--data-directory", root]);
        var model = (MainViewModel)window.DataContext;
        window.Closing += (_, args) => args.Cancel = false;
        using var screenshots = new WpfScreenshotSession(window, TestContext);
        try
        {
            window.WindowState = WindowState.Normal;
            window.Left = SystemParameters.WorkArea.Left;
            window.Top = SystemParameters.WorkArea.Top;
            window.Width = window.MinWidth;
            window.Height = 900;
            IWorkspaceFileChangeRecorder files = GetRecorder(model.ActiveWorkTask);
            foreach (int index in Enumerable.Range(1, 20))
            {
                files.RecordCreated($@"C:\Workspaces\ResizeDemo\src\ChangedFile{index:00}.cs", "Example change");
            }
            await WpfInput.WaitAsync(() => model.ChatViewModel.ChangedFiles?.Count == 20, "Workspace changes were not projected.");
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);

            var view = (ChatView)window.FindName("ChatComposer");
            var changes = (UserControl)view.FindName("WorkspaceChangesPanel");
            var composer = (FrameworkElement)view.FindName("ComposerPanel");
            var expander = (Expander)changes.FindName("WorkspaceChangesExpander");
            var list = (ScrollViewer)changes.FindName("ChangedFilesScrollViewer");
            var header = (ToggleButton)expander.Template.FindName("HeaderSite", expander);
            var grip = (Thumb)expander.Template.FindName("ResizeGrip", expander);
            var linePosition = new Point(200, header.ActualHeight / 2);
            await WpfInput.ClickAsync(header, linePosition);
            await WpfInput.WaitAsync(() => expander.IsExpanded && grip.IsVisible, "The collapsed header did not expand from the line area.");
            await screenshots.CaptureAsync("workspace-changes-before-drag");
            Assert.IsTrue(double.IsNaN(list.Height));
            Assert.AreEqual(240, list.ActualHeight, 1);

            await WpfInput.DragVerticallyAsync(grip, -120);
            Assert.AreEqual(360, list.ActualHeight, 2);
            Assert.IsTrue(expander.IsExpanded);
            await screenshots.CaptureAsync("workspace-changes-after-drag");

            await WpfInput.DragVerticallyAsync(grip, 72);
            Assert.AreEqual(288, list.ActualHeight, 2);
            Assert.IsTrue(expander.IsExpanded);

            await WpfInput.ClickAsync(header, new Point(11, header.ActualHeight / 2));
            await WpfInput.WaitAsync(() => !expander.IsExpanded, "The title arrow did not collapse the list.");
            await WpfInput.ClickAsync(header, linePosition);
            await WpfInput.WaitAsync(() => expander.IsExpanded && grip.IsVisible, "The collapsed header did not reopen.");
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(288, list.ActualHeight, 2);

            await WpfInput.DragVerticallyAsync(grip, -280);
            double tallHeight = list.ActualHeight;
            window.Height = window.MinHeight;
            await WpfInput.WaitAsync(() => list.ActualHeight < tallHeight - 20, "The list did not shrink with the window.");
            var conversation = (FrameworkElement)window.FindName("HistoryConversation");
            Assert.IsLessThanOrEqualTo(conversation.ActualHeight + 1,
                composer.TranslatePoint(new Point(0, composer.ActualHeight), conversation).Y);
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
