using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using NINA.Core.Utility;

namespace WhenPlugin.When;

/// <summary>WPF value converter that pretty-prints an expression value depending on a target format.</summary>
public class ValConverter : IMultiValueConverter
{
	private const int VALUE_EXPR = 0;

	public object Convert(object[] value, Type targetType, object parameter, CultureInfo culture)
	{
		if (value == null)
		{
			Logger.Warning("WTF? ValConverter got null value array.");
			return new SolidColorBrush(Colors.Red);
		}
		object obj = value[0];
		if (obj == null || object.Equals(obj, DependencyProperty.UnsetValue))
		{
			return new SolidColorBrush(Colors.Red);
		}
		Expr expr = obj as Expr;
		if (expr != null && expr.Error == null && expr.Value != 0.0)
		{
			return new SolidColorBrush(Colors.GreenYellow);
		}
		if (expr != null && expr.Error != null && expr.Error.StartsWith("*"))
		{
			return new SolidColorBrush(Colors.Yellow);
		}
		return new SolidColorBrush(Colors.Orange);
	}

	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotImplementedException();
	}
}
