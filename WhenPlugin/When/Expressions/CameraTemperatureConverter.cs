using System;
using System.Globalization;
using System.Windows.Data;
using NINA.Core.Locale;

namespace WhenPlugin.When;

/// <summary>WPF value converter for camera temperature — formats with units and tolerates 'no camera connected'.</summary>
public class CameraTemperatureConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		if (System.Convert.ToInt32(value) == -1)
		{
			return "(" + Loc.Instance["LblCamera"] + ")";
		}
		return $"({value})";
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
	{
		throw new NotImplementedException();
	}
}
