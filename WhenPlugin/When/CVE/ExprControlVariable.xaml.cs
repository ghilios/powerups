using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Variant of <see cref="ExprControl"/> for variable-binding contexts. The XAML
/// is structurally similar but exposes a different keyboard/tooltip shape so
/// the <c>SetVariable</c>/<c>ResetVariable</c> instructions can disambiguate
/// "this is a write target" from "this is a read".
/// </summary>
public partial class ExprControlVariable : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(ExprControlVariable));

    public static readonly DependencyProperty ExpProperty =
        DependencyProperty.Register(nameof(Exp), typeof(Expr), typeof(ExprControlVariable));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public Expr Exp
    {
        get => (Expr)GetValue(ExpProperty);
        set => SetValue(ExpProperty, value);
    }

    public ExprControlVariable()
    {
        InitializeComponent();
    }

    public void ShowConstants(object sender, ToolTipEventArgs e) => Symbol.ShowSymbols(sender);

    public void IfConstant_PredicateToolTip(object sender, ToolTipEventArgs e)
    {
    }
}
