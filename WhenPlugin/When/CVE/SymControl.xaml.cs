using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Symbol-only variant of the expression family of controls: shows the
/// resolved value of an <see cref="Expr"/> (no editing surface). Used where
/// the expression is decorative — e.g. the read-out cell next to a variable
/// row in the Options tab.
/// </summary>
public partial class SymControl : UserControl
{
    public static readonly DependencyProperty ExpProperty =
        DependencyProperty.Register(nameof(Exp), typeof(Expr), typeof(SymControl));

    public Expr Exp
    {
        get => (Expr)GetValue(ExpProperty);
        set => SetValue(ExpProperty, value);
    }

    public SymControl()
    {
        InitializeComponent();
    }

    public void ShowConstants(object sender, ToolTipEventArgs e) => Symbol.ShowSymbols(sender);

    public void IfConstant_PredicateToolTip(object sender, ToolTipEventArgs e)
    {
    }
}
