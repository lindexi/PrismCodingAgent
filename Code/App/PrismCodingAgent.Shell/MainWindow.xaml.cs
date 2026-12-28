using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using PrismCodingAgent.CodingShell.ViewModels;
using PrismCodingAgent.CodingShell.Views;

namespace PrismCodingAgent.CodingShell;

/// <summary>主窗口及退出确认交互。</summary>
public partial class MainWindow : Window
{
    private bool _isCleaningUp;
    private bool _allowClose;
    private bool _shutdownRequested;
    private IInputElement? _previousFocus;

    public MainWindow()
    {
        InitializeComponent();
        MainContent.RegisterWindowNames(this);
        Resources.MergedDictionaries.Add(MainContent.Resources);
        Resources.MergedDictionaries.Add(MainContent.MessageResources);
        CommandBindings.Add(ChatMessageResources.CreateCopyBinding());
        Closing += OnClosing;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        if (ExitOverlay.IsVisible) return;
        _previousFocus = Keyboard.FocusedElement;
        MainContent.IsEnabled = false;
        ExitOverlay.Visibility = Visibility.Visible;
        CancelExitButton.Focus();
    }

    private void OnCancelExit(object sender, RoutedEventArgs e)
    {
        if (_shutdownRequested) return;
        ExitOverlay.Visibility = Visibility.Collapsed;
        MainContent.IsEnabled = true;
        _previousFocus?.Focus();
    }

    private void OnExitKeyDown(object sender, KeyEventArgs e)
    {
        if (!ExitOverlay.IsVisible) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            OnCancelExit(this, e);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
        }
    }

    private async void OnConfirmExit(object sender, RoutedEventArgs e)
    {
        if (_isCleaningUp || !ExitOverlay.IsVisible) return;
        _isCleaningUp = true;
        _shutdownRequested = true;
        CancelExitButton.IsEnabled = false;
        ConfirmExitButton.IsEnabled = false;
        ExitError.Visibility = Visibility.Collapsed;
        ExitProgress.Visibility = Visibility.Visible;
        try
        {
            await App.PrepareExitAsync(DataContext as MainViewModel);
            _allowClose = true;
            Close();
        }
        catch (Exception exception)
        {
            // Event boundary: preserve the window so failed cleanup can be retried.
            await ((App.Current as App)?.ProcessLogger).TryLogDiagnosticAsync("[MainWindow][Close]", "关闭窗口失败。", exception);
            ExitError.Visibility = Visibility.Visible;
        }
        finally
        {
            _isCleaningUp = false;
            ExitProgress.Visibility = Visibility.Collapsed;
            ConfirmExitButton.IsEnabled = true;
        }
    }
}
