using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.ViewModels;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class TaskTitleVisualTests
{
    [TestMethod]
    public void TaskMenuShouldAlignWithTitleCenter()
    {
        var model = new MainViewModel();
        var window = new CodingShell.MainWindow { DataContext = model };
        try
        {
            window.Show();
            window.UpdateLayout();
            var title = window.GetVisualDescendants().OfType<TextBlock>().Single(item => item.Text == model.ActiveWorkTask.DisplayName);
            var menu = window.GetVisualDescendants().OfType<Button>().Single(item => item.Classes.Contains("Icon") && item.Flyout is MenuFlyout);
            var titlePosition = title.TranslatePoint(default, window) ?? throw new InvalidOperationException("Title position unavailable.");
            var menuPosition = menu.TranslatePoint(default, window) ?? throw new InvalidOperationException("Menu position unavailable.");
            Assert.AreEqual(titlePosition.Y + title.Bounds.Height / 2, menuPosition.Y + menu.Bounds.Height / 2, 1);
        }
        finally { window.Close(); }
    }

    [TestMethod]
    public async Task ChangingActiveTaskDisplayNameShouldUpdateWindowTitle()
    {
        await using var model = await WorkTaskTestHost.CreateShellAsync("First");
        var window = new CodingShell.MainWindow { DataContext = model };
        try
        {
            window.Show();
            await model.ActiveWorkTask.WorkTask.RenameAsync("Renamed task");
            StringAssert.Contains(window.Title, "Renamed task");
        }
        finally { window.Close(); }
    }

    [TestMethod]
    public void SwitchingTaskShouldUpdateWindowTitle()
    {
        var first = new WorkTaskItemViewModel(new() { Id = Guid.NewGuid(), DisplayName = "First task" }, new ChatViewModel(), new SessionListViewModel());
        var other = new WorkTaskItemViewModel(new() { Id = Guid.NewGuid(), DisplayName = "Other task" }, new ChatViewModel(), new SessionListViewModel());
        var model = MainViewModel.CreateForTests(first, other);
        var window = new CodingShell.MainWindow { DataContext = model };
        try
        {
            window.Show();
            model.ActivateWorkTaskCommand.Execute(other);
            StringAssert.Contains(window.Title, "Other task");
        }
        finally { window.Close(); }
    }
}
