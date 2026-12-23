using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.Infrastructure;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;
using ModelServiceConnectionView = PrismCodingAgent.CodingShell.Views.ModelServiceConnectionView;
using ModelSettingsView = PrismCodingAgent.CodingShell.Views.ModelSettingsView;
using OpenAIModelCatalogView = PrismCodingAgent.CodingShell.Views.OpenAIModelCatalogView;
using SecretInput = PrismCodingAgent.CodingShell.Views.SecretInput;
using SettingsView = PrismCodingAgent.CodingShell.Views.SettingsView;

namespace PrismCodingAgent.AvaloniaShell.Tests;

/// <summary>通过主界面的真实输入保存模型配置，再删除模型并恢复无模型状态。</summary>
[AvaloniaTestClass]
public sealed class ShellModelSettingsScreenshotTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ModelSettingsShouldSaveAndRemoveModelThroughUserInput()
    {
        await using var session = await ShellScreenshotSession.OpenAsync(TestContext);
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory,
            $"model-settings-screenshot-directory-{Lang.Current.IetfLanguageTag}.txt"), session.DirectoryPath);
        session.Capture("main-without-model");
        Assert.IsEmpty(session.Model.ChatViewModel.AvailableModels);

        Button navigation = session.Window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Name == "SettingsButton");
        await session.ClickAndWaitAsync(navigation);
        session.Capture("settings-opened");
        (ModelSettingsView, ScrollViewer, Button, Button) GetSettingsControls()
        {
            var settings = session.Window.GetVisualDescendants().OfType<SettingsView>().Single();
            return (settings.GetVisualDescendants().OfType<ModelSettingsView>().Single(),
                settings.GetVisualDescendants().OfType<ScrollViewer>().First(),
                settings.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("SaveSettings")),
                settings.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("SettingsBack")));
        }

        var (editor, scroll, save, back) = GetSettingsControls();
        var connection = editor.GetVisualDescendants().OfType<ModelServiceConnectionView>().Single();
        var catalog = editor.GetVisualDescendants().OfType<OpenAIModelCatalogView>().Single();

        void ScrollTo(Control control)
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                session.Window.UpdateLayout();
                Point position = control.TranslatePoint(default, scroll)
                    ?? throw new InvalidOperationException("Settings control is not attached.");
                if (position.Y >= 0 && position.Y + control.Bounds.Height <= scroll.Bounds.Height)
                {
                    return;
                }

                Point wheelPoint = scroll.TranslatePoint(new Point(scroll.Bounds.Width - 30,
                    scroll.Bounds.Height / 2), session.Window)
                    ?? throw new InvalidOperationException("Settings scroll viewer is not attached.");
                session.Window.MouseMove(wheelPoint);
                session.Window.MouseWheel(wheelPoint, new Vector(0, position.Y < 0 ? 3 : -3));
                Dispatcher.UIThread.RunJobs();
            }

            Assert.Fail("Could not scroll the settings control into view using the mouse wheel.");
        }

        void ReplaceText(TextBox input, string value)
        {
            ScrollTo(input);
            session.Click(input);
            session.Window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
            session.Window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.Control);
            session.Window.KeyTextInput(value);
            Dispatcher.UIThread.RunJobs();
        }

        ReplaceText(connection.GetVisualDescendants().OfType<TextBox>()
            .Single(input => input.PlaceholderText == "https://api.openai.com/v1"), "https://model-settings.invalid/v1");
        ReplaceText(connection.GetVisualDescendants().OfType<SecretInput>().Single(), "screenshot-only-key");
        session.Capture("service-connection-edited");

        const string modelId = "screenshot-offline-model";
        ReplaceText(catalog.GetVisualDescendants().OfType<TextBox>().Single(), modelId);
        Button add = catalog.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, Lang.Current.Setup.Models.Add));
        ScrollTo(add);
        session.Click(add);
        session.Capture("model-added");
        var modelCard = editor.GetVisualDescendants().OfType<Border>()
            .Single(border => border.Classes.Contains("ModelCard"));
        ReplaceText(modelCard.GetVisualDescendants().OfType<TextBox>()
            .Single(input => input.Parent is StackPanel panel && panel.Children.OfType<TextBlock>()
                .Any(label => label.Text == Lang.Current.Settings.Models.DisplayName)), "Edited offline model");
        ScrollTo(editor.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, Lang.Current.Settings.Models.AddService)));
        Point bottomWheel = scroll.TranslatePoint(new Point(scroll.Bounds.Width - 30, scroll.Bounds.Height / 2), session.Window)
            ?? throw new InvalidOperationException("Settings scroll viewer is not attached.");
        session.Window.MouseWheel(bottomWheel, new Vector(0, -1000));
        Dispatcher.UIThread.RunJobs();
        session.Capture("model-fields-bottom");
        session.Capture("model-edited");

        await session.ClickAndWaitAsync(save);
        session.Capture("model-saved");
        Assert.HasCount(1, session.Model.ChatViewModel.AvailableModels);
        var paths = CodingChatRoomPaths.Create(Path.Combine(session.DirectoryPath, "AppData"));
        StringAssert.Contains(await File.ReadAllTextAsync(paths.ConfigurationFile.FullName), modelId);
        session.Click(back);
        session.Capture("chat-with-model");
        Assert.IsEmpty(session.Window.GetVisualDescendants().OfType<ModelSettingsView>());

        await session.ClickAndWaitAsync(navigation);
        (editor, scroll, save, back) = GetSettingsControls();
        Button remove = editor.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Classes.Contains("IconDanger"));
        ScrollTo(remove);
        session.Click(remove);
        session.Capture("model-removed");
        await session.ClickAndWaitAsync(save);
        session.Capture("empty-settings-saved");
        Assert.IsFalse((await File.ReadAllTextAsync(paths.ConfigurationFile.FullName)).Contains(modelId, StringComparison.Ordinal));
        session.Click(back);
        session.Capture("main-without-model-restored");
        Assert.IsEmpty(session.Model.ChatViewModel.AvailableModels);
        Assert.IsTrue(session.Window.GetVisualDescendants().OfType<TextBlock>()
            .Any(block => block.Text == Lang.Current.Settings.Models.SetupRequired && block.IsEffectivelyVisible));
    }
}
