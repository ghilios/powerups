using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Visual control hosting an <see cref="Expr"/> in the Sequencer Powerups UI.
/// The XAML side renders the expression text box plus the live-evaluation
/// tooltip; this code-behind owns the dependency-property surface and the
/// tooltip-opening handler that pops the symbol panel.
/// </summary>
/// <remarks>
/// XAML markup, named fields and <c>InitializeComponent</c> are emitted by
/// PresentationBuildTasks into the matching <c>.g.cs</c>; this partial only
/// holds hand-written members.
/// </remarks>
public partial class ExprControl : UserControl
{
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(ExprControl));

    public static readonly DependencyProperty ExpProperty =
        DependencyProperty.Register(nameof(Exp), typeof(Expr), typeof(ExprControl));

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

    public ExprControl()
    {
        InitializeComponent();
    }

    /// <summary>Tooltip-opening hook that materializes the symbol popup. Wired in XAML.</summary>
    public void ShowConstants(object sender, ToolTipEventArgs e)
    {
        Symbol.ShowSymbols(sender);
    }

    /// <summary>Predicate-tooltip hook (intentionally empty; reserved for future use).</summary>
    public void IfConstant_PredicateToolTip(object sender, ToolTipEventArgs e)
    {
    }
}
