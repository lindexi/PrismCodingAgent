using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace PrismCodingAgent.CodingShell.Views;

internal partial class WorkspaceChangesView : UserControl
{
    private const double DefaultListMaxHeight = 240;
    private const double MinimumListHeight = 64;
    private const double ConversationReserve = 72;

    private IPointer? _resizePointer;
    private Border? _resizeGrip;
    private TopLevel? _resizeRoot;
    private double _startY;
    private double _startHeight;
    private bool _hasMoved;
    private double? _requestedHeight;

    public WorkspaceChangesView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, StartResize, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, ContinueResize, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, EndResize, RoutingStrategies.Tunnel);
        LayoutUpdated += (_, _) => UpdateListHeight();
    }

    private void StartResize(object? sender, PointerPressedEventArgs e)
    {
        if (_resizePointer is not null || !ChangesExpander.IsExpanded || TopLevel.GetTopLevel(this) is not { } root
            || e.GetCurrentPoint(root).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || e.Source is not Border grip || !grip.Classes.Contains("WorkspaceChangesResizeGrip"))
        {
            return;
        }

        _resizeRoot = root;
        _resizePointer = e.Pointer;
        _resizeGrip = grip;
        _startY = e.GetPosition(root).Y;
        _startHeight = FileList.Bounds.Height;
        _hasMoved = false;
        grip.PointerCaptureLost += OnResizeCaptureLost;
        e.Pointer.Capture(grip);
        e.Handled = true;
    }

    private void ContinueResize(object? sender, PointerEventArgs e)
    {
        if (e.Pointer == _resizePointer)
        {
            ResizeAt(e);
            e.Handled = true;
        }
    }

    private void EndResize(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer == _resizePointer && e.GetCurrentPoint(_resizeRoot).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonReleased)
        {
            ResizeAt(e);
            e.Handled = true;
            ResetResize();
            e.Pointer.Capture(null);
        }
    }

    private void OnResizeCaptureLost(object? sender, PointerCaptureLostEventArgs e) => ResetResize();

    private void ResetResize()
    {
        if (_resizeGrip is { } grip)
        {
            grip.PointerCaptureLost -= OnResizeCaptureLost;
        }
        _resizeGrip = null;
        _resizePointer = null;
        _resizeRoot = null;
    }

    private void ResizeAt(PointerEventArgs e)
    {
        if (_resizeRoot is not { } root || !ChangesExpander.IsExpanded)
        {
            return;
        }

        // Resizing moves the header, so measure the entire gesture in window coordinates.
        double delta = _startY - e.GetPosition(root).Y;
        if (!_hasMoved && Math.Abs(delta) < 1)
        {
            return;
        }

        _hasMoved = true;
        double limit = GetListHeightLimit(root);
        _requestedHeight = Math.Clamp(_startHeight + delta, Math.Min(MinimumListHeight, limit), limit);
        UpdateListHeight();
    }

    private void UpdateListHeight()
    {
        if (!ChangesExpander.IsExpanded || !IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } root)
        {
            return;
        }

        double limit = GetListHeightLimit(root);
        FileList.MaxHeight = Math.Min(_requestedHeight ?? DefaultListMaxHeight, limit);
        if (_requestedHeight.HasValue)
        {
            FileList.Height = FileList.MaxHeight;
        }
    }

    private double GetListHeightLimit(TopLevel root)
    {
        if (this.GetVisualParent() is not Grid composerHost || composerHost.GetVisualParent() is not Grid chatLayout
            || chatLayout.RowDefinitions.Count == 0 || chatLayout.Bounds.Height <= 0)
        {
            return Math.Max(0, root.ClientSize.Height * 0.45);
        }

        // The composer shares an Auto row with the list. Reserve its desired space before growing that row.
        double reserved = ConversationReserve + chatLayout.RowDefinitions[0].ActualHeight
            + composerHost.Margin.Top + composerHost.Margin.Bottom
            + composerHost.RowSpacing * (composerHost.RowDefinitions.Count - 1)
            + 24 + ClearChangesButton.DesiredSize.Height;
        foreach (var sibling in composerHost.Children)
        {
            if (sibling != this && sibling.IsVisible)
            {
                reserved += sibling.DesiredSize.Height;
            }
        }

        return Math.Max(0, chatLayout.Bounds.Height - reserved);
    }
}
