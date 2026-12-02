using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace PrismCodingAgent.CodingShell.Views;

/// <summary>显示工作区文件变更及其差异预览。</summary>
internal partial class WorkspaceChangesView : UserControl
{
    private const double MinimumListHeight = 64;
    private const double ReservedHistoryHeight = 96;
    private readonly double _defaultMaxHeight;
    private Window? _window;
    private Grid? _conversation;
    private double _availableListHeight;
    private double _dragStartY;
    private double _dragStartHeight;
    private bool _hasDragged;

    /// <summary>初始化工作区变更视图。</summary>
    public WorkspaceChangesView()
    {
        InitializeComponent();
        _defaultMaxHeight = ChangedFilesScrollViewer.MaxHeight;
        _availableListHeight = _defaultMaxHeight;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _window = Window.GetWindow(this);
        _conversation = _window?.FindName("HistoryConversation") as Grid;
        LayoutUpdated += OnLayoutUpdated;
        UpdateHeightLimit();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        LayoutUpdated -= OnLayoutUpdated;
        _conversation = null;
        _window = null;
    }

    private void OnLayoutUpdated(object? sender, EventArgs e) => UpdateHeightLimit();

    private void UpdateHeightLimit()
    {
        if (!ChangedFilesScrollViewer.IsVisible)
        {
            return;
        }

        if (_conversation is { } conversation)
        {
            // Keep the toolbar, the rest of the composer (including attachments), and some history visible.
            double composerWithoutList = conversation.RowDefinitions[3].ActualHeight - ChangedFilesScrollViewer.ActualHeight;
            _availableListHeight = Math.Max(0, conversation.ActualHeight - conversation.RowDefinitions[0].ActualHeight
                - conversation.RowDefinitions[1].ActualHeight - composerWithoutList - ReservedHistoryHeight);
        }
        else if (_window?.Content is FrameworkElement content)
        {
            _availableListHeight = content.ActualHeight / 2;
        }

        double limit = double.IsNaN(ChangedFilesScrollViewer.Height)
            ? Math.Min(_defaultMaxHeight, _availableListHeight)
            : _availableListHeight;
        if (Math.Abs(ChangedFilesScrollViewer.MaxHeight - limit) > 0.01)
        {
            ChangedFilesScrollViewer.MaxHeight = limit;
        }
    }

    private void OnResizeStarted(object sender, DragStartedEventArgs e)
    {
        if (_window is null)
        {
            return;
        }

        _dragStartY = Mouse.GetPosition(_window).Y;
        _dragStartHeight = ChangedFilesScrollViewer.ActualHeight;
        _hasDragged = false;
    }

    private void OnResizeMouseMove(object sender, MouseEventArgs e)
    {
        if (_window is null || sender is not Thumb { IsDragging: true })
        {
            return;
        }

        // The grip moves with the list; measuring from it would feed layout movement back into the drag.
        double delta = _dragStartY - e.GetPosition(_window).Y;
        if (!_hasDragged && delta == 0)
        {
            return;
        }

        _hasDragged = true;
        ChangedFilesScrollViewer.Height = Math.Clamp(_dragStartHeight + delta,
            Math.Min(MinimumListHeight, _availableListHeight), _availableListHeight);
        UpdateHeightLimit();
    }

    private void OnResizeCompleted(object sender, DragCompletedEventArgs e) => _hasDragged = false;
}
