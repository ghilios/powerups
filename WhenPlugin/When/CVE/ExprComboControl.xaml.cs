using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Variant of <see cref="ExprControl"/> that pairs the expression box with a
/// drop-down list of preset values supplied by the host (typically filter
/// names, switch IDs, etc.).
/// </summary>
public partial class ExprComboControl : UserControl
{
    public static readonly DependencyProperty ExpProperty =
        DependencyProperty.Register(nameof(Exp), typeof(Expr), typeof(ExprComboControl));

    public static readonly DependencyProperty ComboProperty =
        DependencyProperty.Register(nameof(Combo), typeof(IList<string>), typeof(ExprComboControl));

    public Expr Exp
    {
        get => (Expr)GetValue(ExpProperty);
        set => SetValue(ExpProperty, value);
    }

    public IList<string> Combo
    {
        get => (IList<string>)GetValue(ComboProperty);
        set => SetValue(ComboProperty, value);
    }

    public ExprComboControl()
    {
        InitializeComponent();
    }

    public void ShowConstants(object sender, ToolTipEventArgs e) => Symbol.ShowSymbols(e);
}
