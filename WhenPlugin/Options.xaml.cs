using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Resource dictionary that backs the plugin's Options tab in NINA. Exported
/// as a <see cref="ResourceDictionary"/> via MEF so NINA's plugin host can
/// pick it up and merge its data templates with its own resources at startup.
/// </summary>
/// <remarks>
/// The bulk of the UI (variable lists, global-constants editor, theme bits)
/// lives in <c>Options.xaml</c>; this code-behind only wires up the symbol
/// popup that appears when a user hovers over an expression.
/// </remarks>
[Export(typeof(ResourceDictionary))]
public partial class Options : ResourceDictionary
{
    public Options()
    {
        InitializeComponent();
    }

    public void ShowConstants(object sender, ToolTipEventArgs e) => Symbol.ShowSymbols(sender);
}
