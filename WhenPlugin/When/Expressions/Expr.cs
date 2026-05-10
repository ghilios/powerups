using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;
using NCalc;
using NCalc.Exceptions;
using NCalc.Handlers;
using NINA.Astrometry;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>
/// A Powerups expression — an <see href="https://github.com/ncalc/ncalc">NCalc</see>-
/// backed string that can reference any combination of:
/// </summary>
/// <list type="bullet">
///   <item>Local <see cref="Symbol"/>s scoped to the enclosing container.</item>
///   <item>Global constants from the plugin Options tab.</item>
///   <item>Live device data — <c>Camera.CCDTemperature</c>, <c>Switch.Heater</c>, etc.</item>
///   <item>Astronomy helpers — <c>SunAltitude</c>, <c>MoonIllumination</c>, <c>LST</c>, …</item>
///   <item>Any built-in NCalc operator/function (arithmetic, comparison, conditional, math).</item>
/// </list>
/// <remarks>
/// <para>
/// An <see cref="Expr"/> caches both the parsed NCalc tree and the most
/// recent evaluation result so that the UI can present <see cref="ValueString"/>
/// without re-parsing on every binding tick. Re-evaluation happens in two
/// flavours:
/// </para>
/// <list type="bullet">
///   <item><see cref="Evaluate"/> — synchronous; recomputes <see cref="Value"/>,
///         <see cref="StringValue"/> and any error from the current
///         <see cref="Expression"/> text.</item>
///   <item>Property-change reactivity — dependent <see cref="Symbol"/>s
///         subscribe via <see cref="ISubscriber"/> so a referenced
///         variable's update propagates here automatically.</item>
/// </list>
/// <para>
/// Errors from NCalc parsing or evaluation are captured in <see cref="Error"/>
/// rather than thrown — the UI displays them inline rather than as a popup.
/// </para>
/// </remarks>
[JsonObject(MemberSerialization.OptIn)]
public class Expr : BaseINPC
{
	private string _expression = "";

	private object LOCK = new object();

	private double iDefault = double.NaN;

	private List<string> iGaugeSwitchData;

	private List<string> iWeatherData;

	private static Dictionary<string, object> EmptyDictionary = new Dictionary<string, object>();

	private double _value = double.NaN;

	private string _error;

	private const long ONE_YEAR = 31536000L;

	public Dictionary<string, Symbol> Resolved = new Dictionary<string, Symbol>();

	public Dictionary<string, object> Parameters = new Dictionary<string, object>();

	public static Random RNG = new Random();

	public static string NOT_DEFINED = "Parameter was not defined (Parameter";

	public SolidColorBrush InfoButtonColor
	{
		get
		{
			if (Error == null)
			{
				return new SolidColorBrush(Colors.White);
			}
			if (!JustWarnings(Error))
			{
				return new SolidColorBrush(Colors.Red);
			}
			return new SolidColorBrush(Colors.Orange);
		}
		set
		{
		}
	}

	public string InfoButtonChar
	{
		get
		{
			if (Error == null)
			{
				return "ⓘ";
			}
			return "⚠";
		}
		set
		{
		}
	}

	public double InfoButtonSize
	{
		get
		{
			if (Error == null)
			{
				return 24.0;
			}
			return 18.0;
		}
		set
		{
		}
	}

	public string InfoButtonMargin
	{
		get
		{
			if (Error == null)
			{
				return "5,-2,0,0";
			}
			return "5,2,0,0";
		}
		set
		{
		}
	}

	[JsonProperty]
	public virtual string Expression
	{
		get
		{
			return _expression;
		}
		set
		{
			if (value == null)
			{
				return;
			}
			value = value.Trim();
			if (value.Length == 0)
			{
				IsExpression = false;
				if (!double.IsNaN(Default))
				{
					Value = Default;
				}
				else
				{
					Value = double.NaN;
				}
				_expression = value;
				Parameters.Clear();
				Resolved.Clear();
				References.Clear();
				Error = null;
				return;
			}
			if (value.StartsWith('%') && value.EndsWith('%') && value.Length > 2)
			{
				value = "__ENV_" + value.Substring(1, value.Length - 2);
			}
			if (value.StartsWith("~~"))
			{
				Symbol.DumpSymbols();
				value = value.Substring(2);
			}
			if (value != _expression && IsExpression)
			{
				foreach (KeyValuePair<string, Symbol> item in Resolved)
				{
					if (item.Value != null)
					{
						item.Value.RemoveConsumer(this);
					}
				}
				Resolved.Clear();
				Parameters.Clear();
			}
			_expression = value;
			if (double.TryParse(value, out var result))
			{
				Error = null;
				IsExpression = false;
				Value = result;
				if (Symbol != null)
				{
					Symbol.SymbolDirty(Symbol);
				}
			}
			else if (Regex.IsMatch(value, "{(\\d+)}"))
			{
				IsExpression = false;
			}
			else
			{
				IsExpression = true;
				Expression expression = new Expression(value, ExpressionOptions.IgnoreCaseAtBuiltInFunctions);
				expression.Parameters = EmptyDictionary;
				IsSyntaxError = false;
				try
				{
					expression.Evaluate();
				}
				catch (NCalcParserException)
				{
					Error = "Syntax Error";
					return;
				}
				catch (Exception)
				{
				}
				References.Clear();
				foreach (string parameterName in expression.GetParameterNames())
				{
					References.Add(parameterName);
				}
				Parameters.Clear();
				Resolved.Clear();
				Evaluate();
				if (Symbol != null)
				{
					Symbol.SymbolDirty(Symbol);
				}
			}
			this.RaisePropertyChanged("Expression");
			this.RaisePropertyChanged("IsAnnotated");
		}
	}

	public double Default
	{
		get
		{
			return iDefault;
		}
		set
		{
			iDefault = value;
			this.RaisePropertyChanged("Default");
			this.RaisePropertyChanged("Value");
			this.RaisePropertyChanged("ValueString");
			this.RaisePropertyChanged("StringValue");
		}
	}

	public string ExprErrors
	{
		get
		{
			if (Error == null)
			{
				return "No errors in Expression";
			}
			if (JustWarnings(Error))
			{
				return "Warning(s): " + Error;
			}
			return "Error(s): " + Error;
		}
		set
		{
		}
	}

	public Symbol Symbol { get; set; }

	public ISequenceEntity SequenceEntity { get; set; }

	[JsonProperty]
	public string Type { get; set; } = "Any";

	public Action<Expr> Setter { get; set; }

	public IList<string> Switches
	{
		get
		{
			return Symbol.GetSwitches();
		}
		set
		{
		}
	}

	public List<string> GenericData
	{
		get
		{
			IList<string> switches = Switches;
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			List<string> list3 = new List<string>();
			foreach (string item in switches)
			{
				if (item.StartsWith("W:"))
				{
					list3.Add(item.Substring(3));
				}
				else if (item.StartsWith("G:") || item.StartsWith("S:"))
				{
					list2.Add(item.Substring(3));
				}
				else
				{
					list.Add(item);
				}
			}
			if (list2.Count > 0)
			{
				list2.Sort();
			}
			else
			{
				list2.Add("None");
			}
			GaugeSwitchData = list2;
			if (list3.Count > 0)
			{
				list3.Sort();
			}
			else
			{
				list3.Add("None");
			}
			WeatherData = list3;
			list.Sort();
			return list;
		}
		set
		{
		}
	}

	public List<string> GaugeSwitchData
	{
		get
		{
			return iGaugeSwitchData;
		}
		set
		{
			iGaugeSwitchData = value;
		}
	}

	public List<string> WeatherData
	{
		get
		{
			return iWeatherData;
		}
		set
		{
			iWeatherData = value;
		}
	}

	public string Constants
	{
		get
		{
			return Symbol.ShowSymbols(this);
		}
		set
		{
		}
	}

	public virtual double Value
	{
		get
		{
			if (double.IsNaN(_value) && !double.IsNaN(Default))
			{
				return Default;
			}
			return _value;
		}
		set
		{
			if (value == _value)
			{
				return;
			}
			if ("Integer".Equals(Type))
			{
				if (StringValue != null)
				{
					Error = "Value must be an Integer";
				}
				value = double.Floor(value);
			}
			_value = value;
			if (Setter != null)
			{
				Setter(this);
			}
			this.RaisePropertyChanged("StringValue");
			this.RaisePropertyChanged("ValueString");
			this.RaisePropertyChanged("IsExpression");
			this.RaisePropertyChanged("DockableValue");
		}
	}

	public virtual string Error
	{
		get
		{
			return _error;
		}
		set
		{
			if (value != _error)
			{
				_error = value;
				this.RaisePropertyChanged("ValueString");
				this.RaisePropertyChanged("IsExpression");
				this.RaisePropertyChanged("IsAnnotated");
				this.RaisePropertyChanged("Error");
				this.RaisePropertyChanged("StringValue");
				this.RaisePropertyChanged("InfoButtonColor");
				this.RaisePropertyChanged("InfoButtonChar");
				this.RaisePropertyChanged("InfoButtonSize");
				this.RaisePropertyChanged("InfoButtonMargin");
			}
		}
	}

	public string StringValue { get; set; }

	public string ValueString
	{
		get
		{
			if (Error != null)
			{
				return Error;
			}
			if (Value == double.NegativeInfinity)
			{
				return StringValue;
			}
			long num = DateTimeOffset.Now.ToUnixTimeSeconds() - 31536000;
			long num2 = num + 63072000;
			if (Value > (double)num && Value < (double)num2)
			{
				DateTime dateTime = ConvertFromUnixTimestamp(Value).ToLocalTime();
				if (dateTime.Day == DateTime.Now.Day + 1)
				{
					return dateTime.ToShortTimeString() + " tomorrow";
				}
				if (dateTime.Day == DateTime.Now.Day - 1)
				{
					return dateTime.ToShortTimeString() + " yesterday";
				}
				return dateTime.ToShortTimeString();
			}
			return Value.ToString();
		}
		set
		{
		}
	}

	public bool IsExpression { get; set; }

	public bool IsSyntaxError { get; set; }

	public bool IsAnnotated
	{
		get
		{
			if (!IsExpression)
			{
				return Error != null;
			}
			return true;
		}
		set
		{
		}
	}

	public HashSet<string> References { get; set; } = new HashSet<string>();

	public bool Dirty { get; set; }

	public bool Volatile { get; set; }

	public bool ImageVolatile { get; set; }

	public bool GlobalVolatile { get; set; }

	public Expr(string exp, Symbol sym)
	{
		Symbol = sym;
		SequenceEntity = (ISequenceEntity)sym;
		Expression = exp;
	}

	public Expr(ISequenceEntity item, string expression)
	{
		SequenceEntity = item;
		Expression = expression;
	}

	public Expr(ISequenceEntity item)
	{
		SequenceEntity = item;
	}

	public Expr(ISequenceEntity item, string expression, string type)
	{
		SequenceEntity = item;
		Type = type;
		Expression = expression;
	}

	public Expr(ISequenceEntity item, string expression, string type, Action<Expr> setter)
	{
		SequenceEntity = item;
		Setter = setter;
		Expression = expression;
		Type = type;
	}

	public Expr(ISequenceEntity item, string expression, string type, Action<Expr> setter, double def)
	{
		SequenceEntity = item;
		Setter = setter;
		Default = def;
		Expression = expression;
		Type = type;
	}

	public Expr(Expr cloneMe)
		: this(cloneMe.SequenceEntity, cloneMe.Expression, cloneMe.Type)
	{
		Setter = cloneMe.Setter;
		Symbol = cloneMe.Symbol;
	}

	public static bool JustWarnings(string error)
	{
		string[] array = error.Split(";");
		bool flag = false;
		bool flag2 = false;
		string[] array2 = array;
		foreach (string text in array2)
		{
			if (text.Contains("Not evaluated") || text.Contains("External"))
			{
				flag2 = true;
			}
			else
			{
				flag = true;
			}
		}
		if (flag2 && !flag)
		{
			return true;
		}
		return false;
	}

	public static string ExprValueString(long value)
	{
		long num = DateTimeOffset.Now.ToUnixTimeSeconds() - 31536000;
		long num2 = num + 63072000;
		if (value > num && value < num2)
		{
			DateTime dateTime = ConvertFromUnixTimestamp(value).ToLocalTime();
			if (dateTime.Day == DateTime.Now.Day + 1)
			{
				return dateTime.ToShortTimeString() + " tomorrow";
			}
			if (dateTime.Day == DateTime.Now.Day - 1)
			{
				return dateTime.ToShortTimeString() + " yesterday";
			}
			return dateTime.ToShortTimeString();
		}
		return value.ToString();
	}

	public static DateTime ConvertFromUnixTimestamp(double timestamp)
	{
		return new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc).AddSeconds(timestamp);
	}

	public long UnixTimeNow()
	{
		return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
	}

	public void ExtensionFunction(string name, FunctionArgs args)
	{
		try
		{
			DateTime dateTime;
			if (args.Parameters.Length != 0)
			{
				try
				{
					dateTime = ConvertFromUnixTimestamp(Convert.ToDouble(args.Parameters[0].Evaluate())).ToLocalTime();
				}
				catch (Exception)
				{
					dateTime = DateTime.MinValue;
				}
			}
			else
			{
				dateTime = DateTime.Now;
			}
			switch (name)
			{
			case "altitude":
			{
				if (args.Parameters.Length < 2)
				{
					throw new ArgumentException();
				}
				double longitude = WhenPlugin.GetLongitude();
				double latitude = WhenPlugin.GetLatitude();
				double num3 = AstroUtil.HoursToDegrees(AstroUtil.GetHourAngle(AstroUtil.GetLocalSiderealTime(DateTime.Now, longitude, (DatabaseInteraction)null), Convert.ToDouble(args.Parameters[0].Evaluate())));
				args.Result = AstroUtil.GetAltitude(num3, latitude, Convert.ToDouble(args.Parameters[1].Evaluate()));
				break;
			}
			case "now":
				args.Result = UnixTimeNow();
				break;
			case "hour":
				args.Result = dateTime.Hour;
				break;
			case "minute":
				args.Result = dateTime.Minute;
				break;
			case "day":
				args.Result = dateTime.Day;
				break;
			case "month":
				args.Result = dateTime.Month;
				break;
			case "year":
				args.Result = dateTime.Year;
				break;
			case "dow":
				args.Result = (int)dateTime.DayOfWeek;
				break;
			case "dateTime":
				args.Result = 0;
				break;
			case "CtoF":
				args.Result = 32.0 + Convert.ToDouble(args.Parameters[0].Evaluate()) * 9.0 / 5.0;
				break;
			case "MStoMPH":
				args.Result = Convert.ToDouble(args.Parameters[0].Evaluate()) * 2.237;
				break;
			case "KPHtoMPH":
				args.Result = Convert.ToDouble(args.Parameters[0].Evaluate()) * 0.621;
				break;
			case "dateString":
				if (args.Parameters.Length < 2)
				{
					throw new ArgumentException();
				}
				args.Result = dateTime.ToString((string)args.Parameters[1].Evaluate());
				break;
			case "defined":
			{
				string identifier = Convert.ToString(args.Parameters[0].Evaluate());
				ISequenceItem runningItem = WhenPlugin.GetRunningItem();
				if (runningItem != null)
				{
					args.Result = Symbol.FindSymbol(identifier, ((IDroppable)runningItem).Parent) != null;
				}
				else
				{
					args.Result = 0;
				}
				break;
			}
			case "startsWith":
			{
				string text3 = Convert.ToString(args.Parameters[0].Evaluate());
				string value3 = Convert.ToString(args.Parameters[1].Evaluate());
				args.Result = text3.StartsWith(value3);
				break;
			}
			case "length":
			{
				string key2 = Convert.ToString(args.Parameters[0].Evaluate());
				if (Symbol.Arrays.TryGetValue(key2, out var value2))
				{
					args.Result = value2.Count;
				}
				else
				{
					args.Result = -1;
				}
				break;
			}
			case "strLength":
				if (args.Parameters[0].Evaluate() is string text)
				{
					args.Result = text.Length;
				}
				else
				{
					args.Result = -1;
				}
				break;
			case "strConcat":
			{
				object obj3 = args.Parameters[0].Evaluate();
				object obj4 = args.Parameters[1].Evaluate();
				if (!(obj3 is string))
				{
					obj3 = obj3.ToString();
				}
				if (!(obj4 is string))
				{
					obj4 = obj4.ToString();
				}
				if (obj3 is string text4 && obj4 is string text5)
				{
					args.Result = text4 + text5;
				}
				else
				{
					args.Result = "";
				}
				break;
			}
			case "strAtPos":
			{
				object? obj = args.Parameters[0].Evaluate();
				object obj2 = args.Parameters[1].Evaluate();
				if (obj is string text2 && obj2 is int num2 && num2 >= 0 && num2 < text2.Length)
				{
					args.Result = Convert.ToString(text2[num2]);
				}
				else
				{
					args.Result = "";
				}
				break;
			}
			case "sumOfValues":
			case "averageOfValues":
			{
				string key = Convert.ToString(args.Parameters[0].Evaluate());
				if (Symbol.Arrays.TryGetValue(key, out var value))
				{
					double num = 0.0;
					foreach (KeyValuePair<object, object> item in value)
					{
						num += (double)item.Value;
					}
					if (name == "sumOfValues")
					{
						args.Result = num;
					}
					else
					{
						args.Result = num / (double)value.Count;
					}
				}
				else
				{
					args.Result = -1;
				}
				break;
			}
			case "random":
				args.Result = RNG.NextDouble();
				break;
			}
		}
		catch (Exception ex2)
		{
			Logger.Error("Error evaluating function " + name + ": " + ex2.Message);
		}
	}

	public void RemoveParameter(string identifier)
	{
		Parameters.Remove(identifier);
		Resolved.Remove(identifier);
		Evaluate();
	}

	public void DebugWrite()
	{
	}

	public void ReferenceRemoved(Symbol sym)
	{
		string identifier = sym.Identifier;
		Parameters.Remove(identifier);
		Resolved.Remove(identifier);
		Evaluate();
	}

	private void AddParameter(string reference, object value)
	{
		Parameters.Add(reference, value);
	}

	private void Resolve(string reference, Symbol sym)
	{
		Parameters.Remove(reference);
		Resolved.Remove(reference);
		if (sym.Expr.Error == null)
		{
			Resolved.Add(reference, sym);
			if (sym.Expr.Value == double.NegativeInfinity)
			{
				AddParameter(reference, sym.Expr.StringValue);
			}
			else if (!double.IsNaN(sym.Expr.Value))
			{
				AddParameter(reference, sym.Expr.Value);
			}
		}
	}

	public void Refresh()
	{
		Parameters.Clear();
		Resolved.Clear();
		Evaluate();
	}

	private void AddError(string s)
	{
		if (Error == null)
		{
			Error = s;
		}
		else
		{
			Error = Error + "; " + s;
		}
	}

	public void Evaluate()
	{
		Evaluate(validateOnly: false);
	}

	public void Evaluate(bool validateOnly)
	{
		if (Monitor.TryEnter(Symbol.SYMBOL_LOCK, 1000))
		{
			try
			{
				if (IsExpression)
				{
					if (Expression.Length == 0)
					{
						IsExpression = false;
						this.RaisePropertyChanged("Value");
						this.RaisePropertyChanged("ValueString");
						this.RaisePropertyChanged("StringValue");
						this.RaisePropertyChanged("IsExpression");
					}
					else if (SequenceEntity != null && Symbol.IsAttachedToRoot(SequenceEntity))
					{
						Dictionary<string, object> switchWeatherKeys = Symbol.GetSwitchWeatherKeys();
						if (Volatile || GlobalVolatile)
						{
							IList<string> list = new List<string>();
							foreach (KeyValuePair<string, Symbol> item in Resolved)
							{
								if (item.Value == null || item.Value.Expr.GlobalVolatile)
								{
									list.Add(item.Key);
								}
							}
							foreach (string item2 in list)
							{
								Resolved.Remove(item2);
								Parameters.Remove(item2);
							}
						}
						Volatile = GlobalVolatile;
						ImageVolatile = false;
						StringValue = null;
						if (Parameters.Count < Resolved.Count)
						{
							Parameters.Clear();
							Resolved.Clear();
						}
						bool flag = false;
						foreach (string reference in References)
						{
							string text = reference;
							if (text.StartsWith("_") && !text.StartsWith("__"))
							{
								text = reference.Substring(1);
							}
							else if (text.StartsWith("$"))
							{
								text = text.Substring(1);
								flag = true;
							}
							if (!ImageVolatile && text.StartsWith("Image_"))
							{
								ImageVolatile = true;
							}
							bool flag2 = Resolved.TryGetValue(text, out var value);
							if (!flag2 || value == null)
							{
								if (!flag2)
								{
									value = Symbol.FindSymbol(text, ((IDroppable)SequenceEntity).Parent);
								}
								if (value != null)
								{
									Resolve(text, value);
									value.AddConsumer(this);
								}
								else
								{
									flag2 = false;
									if (Symbol.SymbolCache.TryGetValue((ISequenceContainer)Symbol.WhenPluginObject.Globals, out var value2) && value2 != null && value2.TryGetValue(text, out var value3))
									{
										Resolve(text, value3);
										value3.AddConsumer(this);
										flag2 = true;
									}
									if (!flag2 && switchWeatherKeys.TryGetValue(text, out var value4))
									{
										Resolved.Remove(text);
										Resolved.Add(text, null);
										Parameters.Remove(text);
										AddParameter(text, value4);
										Volatile = true;
									}
									if (!flag2 && text.StartsWith("__ENV_"))
									{
										string environmentVariable = Environment.GetEnvironmentVariable(text.Substring(6), EnvironmentVariableTarget.User);
										if (environmentVariable == null || !uint.TryParse(environmentVariable, out var result))
										{
											result = 0u;
										}
										Resolved.Remove(text);
										Resolved.Add(text, null);
										Parameters.Remove(text);
										AddParameter(text, result);
										Volatile = true;
									}
								}
							}
						}
						Expression expression = new Expression(Expression, ExpressionOptions.IgnoreCaseAtBuiltInFunctions);
						expression.EvaluateFunction += ExtensionFunction;
						expression.Parameters = Parameters;
						if (expression.HasErrors())
						{
							Error = "Syntax Error";
						}
						else
						{
							Error = null;
							try
							{
								if (Parameters.Count != References.Count)
								{
									foreach (string reference2 in References)
									{
										string text2 = reference2;
										if (text2.StartsWith('_') || text2.StartsWith('@'))
										{
											text2 = text2.Substring(1);
										}
										if (!Parameters.ContainsKey(text2))
										{
											if (Symbol.FindSymbol(text2, ((IDroppable)SequenceEntity).Parent) is SetVariable { Executed: false })
											{
												AddError("Not evaluated: " + reference2);
											}
											else if (reference2.StartsWith("_"))
											{
												AddError("Reference: " + reference2);
											}
											else if (reference2.StartsWith('$') && flag && validateOnly)
											{
												AddError("External: " + text2);
											}
											else
											{
												AddError("Undefined: " + reference2);
											}
										}
									}
									this.RaisePropertyChanged("Error");
									this.RaisePropertyChanged("ValueString");
									this.RaisePropertyChanged("StringValue");
									this.RaisePropertyChanged("Value");
								}
								else
								{
									object obj = expression.Evaluate();
									if (obj is bool flag3)
									{
										Value = (flag3 ? 1 : 0);
										Error = null;
									}
									else
									{
										try
										{
											Value = Convert.ToDouble(obj);
											Error = null;
										}
										catch (Exception)
										{
											string stringValue = (string)obj;
											StringValue = stringValue;
											Value = double.NegativeInfinity;
											if ("Integer".Equals(Type))
											{
												Error = "Syntax error";
											}
										}
									}
									this.RaisePropertyChanged("Error");
									this.RaisePropertyChanged("StringValue");
									this.RaisePropertyChanged("ValueString");
									this.RaisePropertyChanged("Value");
								}
							}
							catch (ArgumentException ex2)
							{
								string text3 = ex2.Message;
								if (text3.IndexOf(NOT_DEFINED) == 0)
								{
									string text4 = text3.Substring(NOT_DEFINED.Length).TrimEnd(')');
									if (!text4.StartsWith("'_"))
									{
										Logger.Error("? Linda's error: " + ex2.Message);
										text3 = "Reference";
									}
									else
									{
										text3 = "Undefined: " + text4;
									}
								}
								Error = text3;
							}
							catch (Exception ex3)
							{
								if (ex3 is NCalcEvaluationException || ex3 is NCalcParserException)
								{
									Error = "Syntax Error";
									return;
								}
								Error = "Unknown Error; see log";
								Logger.Warning("Exception evaluating " + Expression + ": " + ex3.Message);
							}
							Dirty = false;
						}
					}
				}
				return;
			}
			finally
			{
				Monitor.Exit(Symbol.SYMBOL_LOCK);
			}
		}
		Logger.Error("Evaluate could not get SYMBOL_LOCK: " + (object)this);
	}

	public void Validate(IList<string> issues)
	{
		if (Error != null || Volatile)
		{
			if (Expression != null && Expression.Length == 0 && Value == Default)
			{
				Error = null;
			}
			Evaluate(validateOnly: true);
			{
				foreach (KeyValuePair<string, Symbol> item in Resolved)
				{
					if (item.Value == null || item.Value.Expr.GlobalVolatile)
					{
						GlobalVolatile = true;
					}
				}
				return;
			}
		}
		if (double.IsNaN(Value) && Expression.Length > 0)
		{
			Error = "Not evaluated";
		}
		else if (Expression.Length != 0 && Value == Default && Error == null)
		{
			Evaluate(validateOnly: true);
		}
	}

	public void Validate()
	{
		Validate(null);
	}

	public void NotNegative(Expr expr)
	{
		if (expr.Value < 0.0)
		{
			expr.Error = "Must not be negative";
		}
	}

	public static void AddExprIssues(IList<string> issues, params Expr[] exprs)
	{
		foreach (Expr expr in exprs)
		{
			expr.Validate();
			if (expr != null && expr.Error != null && !JustWarnings(expr.Error))
			{
				issues.Add(expr.Error);
			}
		}
	}

	public override string ToString()
	{
		string value = ((Symbol != null) ? Symbol.Identifier : SequenceEntity.Name);
		if (Error != null)
		{
			return $"'{Expression}' in {value}, References: {References.Count}, Error: {Error}";
		}
		if (Expression.Length == 0)
		{
			return "None";
		}
		return $"Expression: {Expression} in {value}, References: {References.Count}, Value: {Value}";
	}
}
