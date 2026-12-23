using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PrismCodingAgent.CodingShell.ViewModels;
using Lang = PrismCodingAgent.CodingShell.Localizations.Lang;
using SettingsView = PrismCodingAgent.CodingShell.Views.SettingsView;

namespace PrismCodingAgent.AvaloniaShell.Tests;

[AvaloniaTestClass]
public sealed class LocalizationTests
{
    [TestMethod]
    public void WhenReadingDefaultThenChineseTextIsAvailable()
    {
        Assert.AreEqual("设置", Lang.Default.Settings.Navigation);
    }

    [TestMethod]
    public void WhenSwitchingToEnglishThenTextChanges()
    {
        Lang.SwitchLanguage("en");

        Assert.AreEqual("Settings", Lang.Current.Settings.Navigation);
    }

    [TestMethod]
    public void WhenSwitchingLanguageThenCurrentObjectRemainsStable()
    {
        var current = Lang.Current;
        Lang.SetCurrent(current.IetfLanguageTag == "en" ? "zh-Hans" : "en");

        Assert.AreSame(current, Lang.Current);
    }

    [TestMethod]
    public void WhenSwitchingLanguageThenCurrentNotifiesBindings()
    {
        string target = Lang.Current.IetfLanguageTag == "en" ? "zh-Hans" : "en";
        var current = (INotifyPropertyChanged)Lang.Current;
        int notifications = 0;
        PropertyChangedEventHandler handler = (_, _) => notifications++;
        current.PropertyChanged += handler;
        try
        {
            Lang.SetCurrent(target);

            Assert.IsGreaterThan(0, notifications);
        }
        finally
        {
            current.PropertyChanged -= handler;
        }
    }

    [TestMethod]
    public void WhenSwitchingLanguageThenExistingSettingsViewUpdates()
    {
        string target = Lang.Current.IetfLanguageTag == "en" ? "zh-Hans" : "en";
        var window = new Window { Content = new SettingsView { DataContext = new SettingsViewModel() } };
        window.Show();
        try
        {
            var title = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == Lang.Current.Settings.Navigation);

            Lang.SwitchLanguage(target);
            Dispatcher.UIThread.RunJobs();

            Assert.AreEqual(Lang.Current.Settings.Navigation, title.Text);
        }
        finally
        {
            window.Close();
        }
    }
}
