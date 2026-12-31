using System.Windows.Controls;

namespace PrismCodingAgent.CodingShell.Views;

/// <summary>显示首次使用时的模型配置引导。</summary>
public partial class ModelSetupView : UserControl
{
    /// <summary>初始化模型配置引导视图。</summary>
    public ModelSetupView()
    {
        InitializeComponent();
        Loaded += static (_, _) => Services.LanguageServerInstallCommand.Install();
    }
}
