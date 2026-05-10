using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;
using NINA.Core.Utility;
using NINA.Sequencer;

namespace WhenPlugin.When;

/// <summary>WPF value converter that reflects an expression's resolved value (or its error text) back to the UI.</summary>
public class ExprConverter : IMultiValueConverter
{
	public static Dictionary<ISequenceEntity, bool> ValidityCache = new Dictionary<ISequenceEntity, bool>();

	public static string NOT_DEFINED = "Parameter was not defined (Parameter";

	private const int VALUE_EXP = 0;

	private const int VALUE_STRING_VALUE = 1;

	private const int VALUE_COMBO = 2;

	private long NowInSeconds;

	private long NowPlusOneYear;

	private long NowMinusOneYear;

	private const int ONE_YEAR = 31536000;

	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
	{
		Expr expr = values[0] as Expr;
		if (NowInSeconds == 0L)
		{
			NowInSeconds = DateTimeOffset.Now.ToUnixTimeSeconds();
			NowPlusOneYear = NowInSeconds + 31536000;
			NowMinusOneYear = NowInSeconds - 31536000;
		}
		try
		{
			if (expr != null)
			{
				if (expr.Error != null)
				{
					return "";
				}
				if (!expr.IsExpression)
				{
					return "{Not an Expression}";
				}
				string text;
				if (expr.Error == null)
				{
					if (expr.SequenceEntity is ITrueFalse)
					{
						text = ((expr.Value != 0.0) ? "True" : "False");
					}
					else if (expr.Value == double.NegativeInfinity)
					{
						text = expr.ValueString;
					}
					else if (expr.Value > (double)NowMinusOneYear && expr.Value < (double)NowPlusOneYear)
					{
						text = expr.ValueString;
					}
					else
					{
						text = Math.Round(expr.Value, 2).ToString();
						if (values.Length > 2 && values[2] != null)
						{
							IList<string> list = (IList<string>)values[2];
							int num = (int)expr.Value;
							if (num >= 0 && num < list.Count)
							{
								text = list[num];
							}
						}
					}
				}
				else
				{
					text = expr.Error;
				}
				return "{" + text + "}";
			}
			return "{??}";
		}
		catch (Exception ex)
		{
			Logger.Error("ExprConverter: " + ex.Message);
			Logger.Error(ex.StackTrace);
			return "{Exception}";
		}
	}

	private object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotImplementedException();
	}

	object[] IMultiValueConverter.ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
	{
		throw new NotImplementedException();
	}
}
