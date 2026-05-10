using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Variant of <see cref="ExprControl"/> that surfaces a hint/placeholder. Used
/// where the expression is optional and the UI wants to suggest a sensible
/// default value (visible when <see cref="Expr"/> is empty).
/// </summary>
public partial class ExprHintControl : UserControl
{
    public static readonly DependencyProperty ExpProperty =
        DependencyProperty.Register(nameof(Exp), typeof(Expr), typeof(ExprHintControl));

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(ExprHintControl));

    public static readonly DependencyProperty DefaultProperty =
        DependencyProperty.Register(nameof(Default), typeof(string), typeof(ExprHintControl));

    public Expr Exp
    {
        get => (Expr)GetValue(ExpProperty);
        set => SetValue(ExpProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Default
    {
        get => (string)GetValue(DefaultProperty);
        set => SetValue(DefaultProperty, value);
    }

    public ExprHintControl()
    {
        InitializeComponent();
    }

    public void ShowConstants(object sender, ToolTipEventArgs e) => Symbol.ShowSymbols(sender);
}
