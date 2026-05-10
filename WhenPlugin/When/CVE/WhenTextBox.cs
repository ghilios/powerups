using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>TextBox specialization with a HintText dependency property — used in expression-editing rows in the Options tab.</summary>
public class WhenTextBox : TextBox
{
	public static readonly DependencyProperty HintTextProperty;

	public string HintText
	{
		get
		{
			return (string)((DependencyObject)this).GetValue(HintTextProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(HintTextProperty, (object)value);
		}
	}

	static WhenTextBox()
	{
		HintTextProperty = DependencyProperty.Register("HintText", typeof(string), typeof(WhenTextBox), (PropertyMetadata)new UIPropertyMetadata((object)string.Empty));
		FrameworkElement.DefaultStyleKeyProperty.OverrideMetadata(typeof(WhenTextBox), (PropertyMetadata)new FrameworkPropertyMetadata((object)typeof(WhenTextBox)));
	}
}
