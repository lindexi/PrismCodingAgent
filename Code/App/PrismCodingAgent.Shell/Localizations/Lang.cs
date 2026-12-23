using DotNetCampus.Localizations;

namespace PrismCodingAgent.CodingShell.Localizations;

/// <summary>提供应用界面文本及运行时语言通知。</summary>
[LocalizedConfiguration
(
    Default = "zh-Hans",
    Current = "zh-Hans",
    EnsureKeysIdentical = true,
    GenerationMode = GenerationMode.Dictionary,
    DependencyMode = DependencyMode.Library,
    NotificationMode = NotificationMode.CurrentCulturePropertyChanged
)]
public static partial class Lang
{
    internal static event System.Action? LanguageChanged;

    /// <summary>切换界面语言，并在所有资源更新后通知依赖多个资源的计算属性。</summary>
    public static void SwitchLanguage(string languageTag)
    {
        SetCurrent(languageTag);
        LanguageChanged?.Invoke();
    }

    internal static string Format(LocalizedString<object> text, object? argument) => text.ToString(argument!);

    internal static string Format(LocalizedString<object, object> text, object? first, object? second) => text.ToString
        (first!, second!);

    internal static string Format
        (LocalizedString<object, object, object> text, object? first, object? second, object? third)
        => text.ToString(first!, second!, third!);
}