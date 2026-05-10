using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Data;
using NINA.Astrometry;
using NINA.Core.Interfaces;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Equipment.MyDome;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Equipment.MyFlatDevice;
using NINA.Equipment.Equipment.MyFocuser;
using NINA.Equipment.Equipment.MyGuider;
using NINA.Equipment.Equipment.MyGuider.PHD2;
using NINA.Equipment.Equipment.MyGuider.PHD2.PhdEvents;
using NINA.Equipment.Equipment.MyRotator;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Equipment.MySwitch;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Equipment.MyWeatherData;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Plugin.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Namotion.Reflection;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>
/// Abstract base for every named entity that participates in expression
/// evaluation: <see cref="SetConstant"/>, <see cref="SetVariable"/>,
/// <see cref="SetGlobalVariable"/>, <see cref="InitializeArray"/>, etc.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="Symbol"/> sits in the sequencer tree like any other
/// <see cref="SequenceItem"/>; it is "executed" by simply being walked,
/// at which point its <see cref="Symbol.Value"/> /
/// <see cref="Symbol.StringValue"/> become available to expressions in
/// sibling and descendant items.
/// </para>
/// <para>
/// The class also owns a host of <c>static</c> infrastructure:
/// </para>
/// <list type="bullet">
///   <item><see cref="GlobalContainer"/> — the parentless container that
///         holds the user's ten global constants; populated from
///         <see cref="WhenPlugin.CreateGlobalSetConstants"/>.</item>
///   <item>The mediator hooks (<see cref="InitMediators"/>) that let
///         expressions read live device values via NINA's mediators.</item>
///   <item>A flock of static caches keyed by sequence container so each
///         scope's symbol dictionary can be looked up in O(1).</item>
/// </list>
/// </remarks>
[JsonObject(MemberSerialization.OptIn)]
public abstract class Symbol : SequenceItem, IValidatable
{
	public class SymbolDictionary : ConcurrentDictionary<string, Symbol>
	{
		public static explicit operator ConcurrentDictionary<object, object>(SymbolDictionary v)
		{
			throw new NotImplementedException();
		}
	}

	public class Keys : Dictionary<string, object>
	{
	}

	public class Array : Dictionary<object, object>
	{
	}

	public class VariableMessage
	{
		public object value;

		public DateTimeOffset? expiration;

		public VariableMessage(object value, DateTimeOffset? expiration)
		{
			this.value = value;
			this.expiration = expiration;
		}
	}

	public class Subscriber : ISubscriber
	{
		Task ISubscriber.OnMessageReceived(IMessage message)
		{
			Logger.Info("Received message from " + message.Sender + " re: " + message.Topic);
			if (message.Sender == "Target Scheduler")
			{
				if (message.Topic == "TargetScheduler-WaitStart")
				{
					DateTimeOffset dateTimeOffset = new DateTimeOffset((DateTime)message.Content);
					MessageKeys["TS_WaitStart"] = new VariableMessage(dateTimeOffset.ToUnixTimeSeconds(), message.Expiration);
				}
				else if (message.Topic == "TargetScheduler-NewTargetStart" || message.Topic == "TargetScheduler-TargetStart")
				{
					MessageKeys["TS_TargetName"] = new VariableMessage(message.Content, message.Expiration);
					Logger.Info("TS_TargetName = " + message.Content);
					Logger.Info("Expires at " + message.Expiration.ToString());
					message.CustomHeaders.TryGetValue("ProjectName", out var value);
					if (value != null)
					{
						string value2 = (string)value;
						MessageKeys["TS_ProjectName"] = new VariableMessage(value2, message.Expiration);
					}
					message.CustomHeaders.TryGetValue("Rotation", out value);
					if (value != null)
					{
						double num = (double)value;
						MessageKeys["TS_Target_Rotation"] = new VariableMessage(num, message.Expiration);
					}
					message.CustomHeaders.TryGetValue("Coordinates", out value);
					if (value != null)
					{
						Coordinates val = (Coordinates)value;
						MessageKeys["TS_Target_RA"] = new VariableMessage(val.RA, message.Expiration);
						MessageKeys["TS_Target_Dec"] = new VariableMessage(val.Dec, message.Expiration);
					}
				}
				else
				{
					Logger.Info("Message not handled");
				}
			}
			return Task.CompletedTask;
		}
	}

	public static ConcurrentDictionary<ISequenceContainer, SymbolDictionary> SymbolCache = new ConcurrentDictionary<ISequenceContainer, SymbolDictionary>();

	public static ConcurrentDictionary<Symbol, List<string>> Orphans = new ConcurrentDictionary<Symbol, List<string>>();

	public static SequenceContainer GlobalContainer = (SequenceContainer)new SequentialContainer
	{
		Name = "Global Constants"
	};

	public static SequenceContainer GlobalVariables = (SequenceContainer)new SequentialContainer
	{
		Name = "Global Variables"
	};

	public static readonly string VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

	private ISequenceContainer LastParent;

	protected static bool Debugging = false;

	private string _identifier = "";

	private string _definition = "";

	private Expr _expr;

	public ConcurrentDictionary<Expr, byte> Consumers = new ConcurrentDictionary<Expr, byte>();

	private static string[] WeatherData = new string[13]
	{
		"CloudCover", "DewPoint", "Humidity", "Pressure", "RainRate", "SkyBrightness", "SkyQuality", "SkyTemperature", "StarFWHM", "Temperature",
		"WindDirection", "WindGust", "WindSpeed"
	};

	public static Keys MessageKeys = new Keys();

	private static bool TelescopeConnected = false;

	private static bool DomeConnected = false;

	private static bool SafetyConnected = false;

	private static bool FocuserConnected = false;

	private static bool CameraConnected = false;

	private static bool FlatConnected = false;

	private static bool FilterWheelConnected = false;

	private static bool RotatorConnected = false;

	private static bool SwitchConnected = false;

	private static bool WeatherConnected = false;

	private static double HFD = 0.0;

	private static double StarMass = 0.0;

	private static double SNR = 0.0;

	private static ObserverInfo Observer = null;

	public static object SYMBOL_LOCK = new object();

	private static HashSet<string> LoggedOnce = new HashSet<string>();

	private static string[] PierConstants = new string[3] { "PierUnknown", "PierEast", "PierWest" };

	private static string[] RoofConstants = new string[4] { null, "RoofNotOpen", "RoofOpen", "RoofCannotOpenOrRead" };

	private static string[] ShutterConstants = new string[6] { "ShutterNone", "ShutterOpen", "ShutterClosed", "ShutterOpening", "ShutterClosing", "ShutterError" };

	private static string[] CoverConstants = new string[7] { null, "CoverUnknown", "CoverNeitherOpenNorClosed", "CoverClosed", "CoverOpen", "CoverError", "CoverNotPresent" };

	private static string LastTargetName = null;

	private static InputTarget LastTarget = null;

	private static int lastValidRoofStatus = -1;

	private static int invalidRoofStatusCount = 0;

	public bool IsGlobalVariable { get; set; }

	public bool isDataSymbol { get; set; }

	public bool IsDuplicate { get; private set; }

	protected ISequenceContainer LastSParent { get; set; }

	[JsonProperty]
	public string Identifier
	{
		get
		{
			return _identifier;
		}
		set
		{
			if (this.Parent == null)
			{
				_identifier = value;
				return;
			}
			ISequenceContainer val = SParent();
			SymbolDictionary value2 = null;
			if (value == _identifier)
			{
				return;
			}
			if (_identifier.Length != 0 && !IsDuplicate && SymbolCache.TryGetValue(val, out value2))
			{
				if (Debugging)
				{
					Logger.Info("Removing " + value + " from " + ((ISequenceEntity)val).Name);
				}
				value2.TryRemove(value, out var _);
				SymbolDirty(this);
			}
			_identifier = value;
			if (value.Length == 0)
			{
				return;
			}
			if (this.Parent != null)
			{
				if (value2 != null || SymbolCache.TryGetValue(val, out value2))
				{
					try
					{
						if (!value2.TryAdd(Identifier, this))
						{
							_identifier = GenId(value2, Identifier);
						}
						if (Debugging)
						{
							Logger.Info("Adding " + Identifier + " to " + ((ISequenceEntity)val).Name);
						}
					}
					catch (ArgumentException)
					{
						Logger.Warning("Attempt to add duplicate Symbol at same level in sequence: " + Identifier);
					}
				}
				else
				{
					SymbolDictionary symbolDictionary = new SymbolDictionary();
					if (Debugging)
					{
						Logger.Info("Creating new SymbolCache entry for " + this.Name);
					}
					SymbolCache.TryAdd(val, symbolDictionary);
					symbolDictionary.TryAdd(Identifier, this);
				}
			}
			if (this is SetConstant { GlobalName: not null } setConstant)
			{
				setConstant.SetGlobalName(Identifier);
			}
		}
	}

	[JsonProperty]
	public string Definition
	{
		get
		{
			return _definition;
		}
		set
		{
			if (value == _definition)
			{
				if (Expr == null || !(value != Expr.Expression))
				{
					return;
				}
				Logger.Warning("Definition not reflected in Expression; user changed value manually");
			}
			_definition = value;
			if (SParent() != null && Expr != null)
			{
				if (Debugging)
				{
					Logger.Info("Setting Definition for " + Identifier + " in " + ((ISequenceEntity)SParent()).Name + ": " + value);
				}
				Expr.Expression = value;
			}
			this.RaisePropertyChanged("Expr");
			if (this is SetConstant { GlobalValue: not null } setConstant)
			{
				setConstant.SetGlobalValue(value);
			}
		}
	}

	public Expr Expr
	{
		get
		{
			return _expr;
		}
		set
		{
			_expr = value;
			this.RaisePropertyChanged("Expr");
		}
	}

	public IList<string> Issues { get; set; }

	public bool IsReference { get; set; }

	public static WhenPlugin WhenPluginObject { get; set; }

	private static ISwitchMediator SwitchMediator { get; set; }

	private static IWeatherDataMediator WeatherDataMediator { get; set; }

	private static ICameraMediator CameraMediator { get; set; }

	private static IDomeMediator DomeMediator { get; set; }

	private static IFlatDeviceMediator FlatMediator { get; set; }

	private static IFilterWheelMediator FilterWheelMediator { get; set; }

	private static IProfileService ProfileService { get; set; }

	private static IRotatorMediator RotatorMediator { get; set; }

	private static ISafetyMonitorMediator SafetyMonitorMediator { get; set; }

	private static IFocuserMediator FocuserMediator { get; set; }

	private static ITelescopeMediator TelescopeMediator { get; set; }

	private static IMessageBroker MessageBroker { get; set; }

	private static IGuiderMediator GuiderMediator { get; set; }

	private static ConditionWatchdog ConditionWatchdog { get; set; }

	private static IList<string> Switches { get; set; } = new List<string>();

	public static Dictionary<string, Array> Arrays { get; set; } = new Dictionary<string, Array>();

	public static ISubscriber PowerupsSubscriber { get; set; }

	public static Keys SwitchWeatherKeys { get; set; } = new Keys();

	public static SymbolDictionary DataSymbols { get; set; } = new SymbolDictionary();

	public static int LastExitCode { get; set; } = 0;

	[ImportingConstructor]
	public Symbol()
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
	}

	public Symbol(Symbol copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			this.Name = copyMe.Name;
			this.Icon = copyMe.Icon;
			Identifier = copyMe.Identifier;
			Definition = copyMe.Definition;
		}
	}

	public static void Warn(string str)
	{
		Logger.Warning(str);
	}

	private static bool IsAttachedToRoot(ISequenceContainer container)
	{
		for (ISequenceEntity val = (ISequenceEntity)container; val != null; val = (ISequenceEntity)(object)((IDroppable)val).Parent)
		{
			if (val is SequenceRootContainer || (object)val == WhenPluginObject.Globals)
			{
				return true;
			}
		}
		return false;
	}

	public static bool IsAttachedToRoot(ISequenceEntity item)
	{
		if (((IDroppable)item).Parent == null)
		{
			return false;
		}
		return IsAttachedToRoot(((IDroppable)item).Parent);
	}

	public static void SymbolDirty(Symbol sym)
	{
		if (Debugging)
		{
			Logger.Info("SymbolDirty: " + (object)sym);
		}
		List<Symbol> dirtyList = new List<Symbol>();
		iSymbolDirty(sym, dirtyList);
	}

	public static void iSymbolDirty(Symbol sym, List<Symbol> dirtyList)
	{
		dirtyList.Add(sym);
		foreach (KeyValuePair<Expr, byte> consumer in sym.Consumers)
		{
			Expr key = consumer.Key;
			key.ReferenceRemoved(sym);
			Symbol symbol = key.Symbol;
			if (!key.Dirty && symbol != null && !dirtyList.Contains(symbol))
			{
				iSymbolDirty(symbol, dirtyList);
			}
			key.Dirty = true;
			key.Evaluate();
		}
	}

	private string GenId(SymbolDictionary dict, string id)
	{
		dict.TryGetValue(id, out var value);
		if (value is SetGlobalVariable && !IsAttachedToRoot(value.Parent))
		{
			dict[id] = this;
			return id;
		}
		Notification.ShowWarning("The Constant/Variable " + id + " is already defined");
		return "";
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		if (this.Parent == null)
		{
			Logger.Info("Null");
		}
		ISequenceContainer val = SParent();
		if (val == LastSParent)
		{
			return;
		}
		if (!IsAttachedToRoot(this.Parent))
		{
			if (Expr == null)
			{
				return;
			}
			Orphans.TryRemove(this, out var _);
			SymbolDictionary value2;
			if (LastSParent == null)
			{
				Warn("Removed symbol " + ((object)this)?.ToString() + " has no LastSParent?");
			}
			else if (SymbolCache.TryGetValue(LastSParent, out value2))
			{
				if (value2.TryRemove(Identifier, out var _))
				{
					SymbolDirty(this);
				}
				else
				{
					Warn("Deleting " + ((object)this)?.ToString() + " but not in SParent's cache?");
				}
			}
			else
			{
				Warn("Deleting " + ((object)this)?.ToString() + " but SParent has no cache?");
			}
			return;
		}
		LastSParent = val;
		Expr = new Expr(Definition, this);
		try
		{
			if (Identifier != null && Identifier.Length == 0)
			{
				return;
			}
			if (SymbolCache.TryGetValue(val, out var value4))
			{
				try
				{
					if (Debugging)
					{
						Logger.Info("APC: Added " + Identifier + " to " + ((ISequenceEntity)val).Name);
					}
					bool flag = value4.TryAdd(Identifier, this);
					if (!flag && (object)val == GlobalVariables)
					{
						value4.TryGetValue(Identifier, out var value5);
						if (value5 != null)
						{
							Logger.Warning("New Symbol for Global Variable: " + Identifier);
							SymbolDirty(value5);
							value5.Consumers.Clear();
							value4.TryUpdate(Identifier, this, value5);
						}
					}
					else if (!flag)
					{
						Identifier = GenId(value4, Identifier);
						return;
					}
				}
				catch (ArgumentException)
				{
					if ((object)val != WhenPluginObject.Globals)
					{
						IsDuplicate = true;
						Identifier = GenId(value4, Identifier);
						value4.TryAdd(Identifier, this);
					}
				}
			}
			else
			{
				SymbolDictionary symbolDictionary = new SymbolDictionary();
				symbolDictionary.TryAdd(Identifier, this);
				SymbolCache.TryAdd(val, symbolDictionary);
				if (Debugging)
				{
					Logger.Info("APC: Added " + ((ISequenceEntity)val).Name + " to SymbolCache");
					Logger.Info("APC: Added " + Identifier + " to " + ((ISequenceEntity)val).Name);
				}
				foreach (KeyValuePair<Expr, byte> consumer in Consumers)
				{
					consumer.Key.RemoveParameter(Identifier);
				}
			}
		}
		catch (Exception ex2)
		{
			Logger.Error("Exception in Symbol evaluation: " + ex2.Message);
		}
		LastParent = this.Parent;
	}

	protected bool IsAttachedToRoot()
	{
		for (ISequenceContainer parent = this.Parent; parent != null; parent = ((IDroppable)parent).Parent)
		{
			if (parent is SequenceRootContainer)
			{
				return true;
			}
		}
		return false;
	}

	public ISequenceContainer SParent()
	{
		if (this.Parent == null)
		{
			return null;
		}
		if (this is SetGlobalVariable)
		{
			return (ISequenceContainer)GlobalVariables;
		}
		if (this.Parent is CVContainer cVContainer)
		{
			if (cVContainer.Parent is TemplateContainer templateContainer)
			{
				return templateContainer.Parent;
			}
			return cVContainer.Parent;
		}
		return this.Parent;
	}

	public void AddConsumer(Expr expr)
	{
		if (!Consumers.ContainsKey(expr))
		{
			Consumers.TryAdd(expr, 0);
		}
	}

	public void RemoveConsumer(Expr expr)
	{
		if (!Consumers.TryRemove(expr, out var _))
		{
			Warn("RemoveConsumer: " + ((object)expr)?.ToString() + " not found in " + (object)this);
		}
	}

	public static Symbol FindSymbol(string identifier, ISequenceContainer context)
	{
		while (context != null)
		{
			if (SymbolCache.TryGetValue(context, out var value) && value.ContainsKey(identifier))
			{
				if (Debugging)
				{
					Logger.Info("FindSymbol '" + identifier + "' returning " + (object)value[identifier]);
				}
				return value[identifier];
			}
			context = ((IDroppable)context).Parent;
		}
		return FindGlobalSymbol(identifier);
	}

	public static void DumpSymbols()
	{
		foreach (KeyValuePair<ISequenceContainer, SymbolDictionary> item in SymbolCache)
		{
			Logger.Info("\r\nIn SymbolCache for " + ((ISequenceEntity)item.Key).Name);
			foreach (KeyValuePair<string, Symbol> item2 in item.Value)
			{
				Logger.Info("  -- " + item2.Key + " / " + ((object)item2.Value).ToString());
			}
		}
		foreach (KeyValuePair<string, object> switchWeatherKey in GetSwitchWeatherKeys())
		{
			Logger.Info(switchWeatherKey.Key + ": " + switchWeatherKey.Value.ToString());
		}
	}

	public static Symbol FindGlobalSymbol(string identifier)
	{
		Symbol symbol = null;
		if (SymbolCache.TryGetValue((ISequenceContainer)GlobalVariables, out var value))
		{
			foreach (KeyValuePair<string, Symbol> item in value)
			{
				ISequenceEntity sequenceEntity = item.Value.Expr.SequenceEntity;
				if (sequenceEntity == null || !IsAttachedToRoot(sequenceEntity))
				{
					value.TryRemove(item.Key, out var _);
				}
			}
			if (value.ContainsKey(identifier))
			{
				symbol = value[identifier];
				if (!IsAttachedToRoot((ISequenceEntity)symbol))
				{
					return null;
				}
			}
		}
		if (symbol is SetGlobalVariable)
		{
			return symbol;
		}
		return null;
	}

	public static void ShowSymbols(object sender)
	{
		TextBox textBox = (TextBox)sender;
		BindingExpression bindingExpression = textBox.GetBindingExpression(TextBox.TextProperty);
		Expr expr = bindingExpression.ResolvedSource as Expr;
		Dictionary<string, object> switchWeatherKeys = GetSwitchWeatherKeys();
		if (expr == null)
		{
			if (!(bindingExpression.ResolvedSource is Symbol symbol))
			{
				textBox.ToolTip = "??";
				return;
			}
			expr = symbol.Expr;
		}
		Dictionary<string, Symbol> resolved = expr.Resolved;
		int num = resolved.Count;
		object value;
		switch (num)
		{
		case 0:
			if (expr.References.Count == 1)
			{
				textBox.ToolTip = "The symbol is not yet defined";
			}
			else
			{
				textBox.ToolTip = "No defined symbols used in this expression";
			}
			return;
		default:
			value = "Symbols: ";
			break;
		case 1:
			value = "Symbol: ";
			break;
		}
		StringBuilder stringBuilder = new StringBuilder((string?)value);
		foreach (KeyValuePair<string, Symbol> item in resolved)
		{
			Symbol value2 = item.Value;
			stringBuilder.Append(item.Key.ToString());
			if (value2 != null)
			{
				stringBuilder.Append(" (in ");
				stringBuilder.Append(((ISequenceEntity)value2.SParent()).Name);
				ISequenceContainer val = value2.SParent();
				if (val != value2.Parent)
				{
					if (value2.Parent is CVContainer)
					{
						stringBuilder.Append("/" + ((ISequenceEntity)value2.Parent).Name);
						if (((IDroppable)value2.Parent).Parent is TemplateContainer templateContainer)
						{
							stringBuilder.Append("/TBR");
							if (templateContainer.PseudoParent != null && templateContainer.PseudoParent is TemplateByReference templateByReference)
							{
								stringBuilder.Append("-" + templateByReference.TemplateName);
							}
						}
					}
					else if ((object)val != GlobalVariables)
					{
						stringBuilder.Append(" - WTF");
					}
				}
				stringBuilder.Append(") = ");
				stringBuilder.Append((value2.Expr.Error != null) ? value2.Expr.Error : value2.Expr.ValueString);
			}
			else
			{
				stringBuilder.Append(" (Data) = ");
				stringBuilder.Append(switchWeatherKeys.GetValueOrDefault(item.Key, "??"));
			}
			if (--num > 0)
			{
				stringBuilder.Append("; ");
			}
		}
		textBox.ToolTip = stringBuilder.ToString();
	}

	public static string ShowSymbols(Expr exp)
	{
		Dictionary<string, object> switchWeatherKeys = GetSwitchWeatherKeys();
		if (exp == null)
		{
			return "??";
		}
		Dictionary<string, Symbol> resolved = exp.Resolved;
		int num = resolved.Count;
		object value;
		switch (num)
		{
		case 0:
			if (exp.References.Count == 1)
			{
				return "The symbol is not yet defined\r\n";
			}
			return "No defined symbols used in this expression\r\n";
		default:
			value = "Symbols: ";
			break;
		case 1:
			value = "Symbol: ";
			break;
		}
		StringBuilder stringBuilder = new StringBuilder((string?)value);
		foreach (KeyValuePair<string, Symbol> item in resolved)
		{
			Symbol value2 = item.Value;
			stringBuilder.Append(item.Key.ToString());
			if (value2 != null)
			{
				stringBuilder.Append(" (in ");
				stringBuilder.Append(((ISequenceEntity)value2.SParent()).Name);
				if (value2.SParent() != value2.Parent)
				{
					if (value2.Parent is CVContainer)
					{
						stringBuilder.Append("/" + ((ISequenceEntity)value2.Parent).Name);
						if (((IDroppable)value2.Parent).Parent is TemplateContainer templateContainer)
						{
							stringBuilder.Append("/TBR");
							if (templateContainer.PseudoParent != null && templateContainer.PseudoParent is TemplateByReference templateByReference)
							{
								stringBuilder.Append("-" + templateByReference.TemplateName);
							}
						}
					}
					else
					{
						stringBuilder.Append(" - WTF");
					}
				}
				stringBuilder.Append(") = ");
				stringBuilder.Append((value2.Expr.Error != null) ? value2.Expr.Error : value2.Expr.Value.ToString());
			}
			else
			{
				stringBuilder.Append(" (Data) = ");
				stringBuilder.Append(switchWeatherKeys.GetValueOrDefault(item.Key, "??"));
			}
			if (--num > 0)
			{
				stringBuilder.Append("; ");
			}
		}
		stringBuilder.Append("\r\n");
		return stringBuilder.ToString();
	}

	public abstract bool Validate();

	public override string ToString()
	{
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(36, 3);
		defaultInterpolatedStringHandler.AppendLiteral("Symbol: Identifier ");
		defaultInterpolatedStringHandler.AppendFormatted(Identifier);
		defaultInterpolatedStringHandler.AppendLiteral(", in ");
		ISequenceContainer obj = SParent();
		defaultInterpolatedStringHandler.AppendFormatted((obj != null) ? ((ISequenceEntity)obj).Name : null);
		defaultInterpolatedStringHandler.AppendLiteral(" with value ");
		defaultInterpolatedStringHandler.AppendFormatted(Expr.Value);
		return defaultInterpolatedStringHandler.ToStringAndClear();
	}

	public static string RemoveSpecialCharacters(string str)
	{
		if (str == null)
		{
			return "__Null__";
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (char c in str)
		{
			if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '.' || c == '_')
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public static void InitMediators(ISwitchMediator switchMediator, IWeatherDataMediator weatherDataMediator, ICameraMediator cameraMediator, IDomeMediator domeMediator, IFlatDeviceMediator flatMediator, IFilterWheelMediator filterWheelMediator, IProfileService profileService, IRotatorMediator rotatorMediator, ISafetyMonitorMediator safetyMonitorMediator, IFocuserMediator focuserMediator, ITelescopeMediator telescopeMediator, IMessageBroker messageBroker, IGuiderMediator guiderMediator)
	{
		SwitchMediator = switchMediator;
		WeatherDataMediator = weatherDataMediator;
		CameraMediator = cameraMediator;
		DomeMediator = domeMediator;
		FlatMediator = flatMediator;
		FilterWheelMediator = filterWheelMediator;
		ProfileService = profileService;
		RotatorMediator = rotatorMediator;
		SafetyMonitorMediator = safetyMonitorMediator;
		FocuserMediator = focuserMediator;
		TelescopeMediator = telescopeMediator;
		MessageBroker = messageBroker;
		GuiderMediator = guiderMediator;
		ConditionWatchdog = new ConditionWatchdog(UpdateSwitchWeatherData, TimeSpan.FromSeconds(5.0));
		ConditionWatchdog.Start();
		PowerupsSubscriber = (ISubscriber)new Subscriber();
		MessageBroker.Subscribe("TargetScheduler-WaitStart", PowerupsSubscriber);
		MessageBroker.Subscribe("TargetScheduler-TargetStart", PowerupsSubscriber);
		MessageBroker.Subscribe("TargetScheduler-NewTargetStart", PowerupsSubscriber);
	}

	public static Keys GetSwitchWeatherKeys()
	{
		lock (SYMBOL_LOCK)
		{
			return SwitchWeatherKeys;
		}
	}

	public static IList<string> GetSwitches()
	{
		lock (SYMBOL_LOCK)
		{
			return Switches;
		}
	}

	public ConcurrentDictionary<string, Symbol> GetDataSymbols()
	{
		lock (SYMBOL_LOCK)
		{
			return DataSymbols;
		}
	}

	public static void AddSymbolData(string id, double value)
	{
		DataSymbols.ContainsKey(id);
	}

	public static bool SwitchWeatherConnectionStatusCurrent()
	{
		DateTimeOffset.Now.ToUnixTimeMilliseconds();
		if (TelescopeConnected != ((DeviceInfo)((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)TelescopeMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (DomeConnected != ((DeviceInfo)((IDeviceMediator<IDomeVM, IDomeConsumer, DomeInfo>)(object)DomeMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (SafetyConnected != ((DeviceInfo)((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)SafetyMonitorMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (FocuserConnected != ((DeviceInfo)((IDeviceMediator<IFocuserVM, IFocuserConsumer, FocuserInfo>)(object)FocuserMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (CameraConnected != ((DeviceInfo)((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)CameraMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (FlatConnected != ((DeviceInfo)((IDeviceMediator<IFlatDeviceVM, IFlatDeviceConsumer, FlatDeviceInfo>)(object)FlatMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (FilterWheelConnected != ((DeviceInfo)((IDeviceMediator<IFilterWheelVM, IFilterWheelConsumer, FilterWheelInfo>)(object)FilterWheelMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (RotatorConnected != ((DeviceInfo)((IDeviceMediator<IRotatorVM, IRotatorConsumer, RotatorInfo>)(object)RotatorMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (SwitchConnected != ((DeviceInfo)((IDeviceMediator<ISwitchVM, ISwitchConsumer, SwitchInfo>)(object)SwitchMediator).GetInfo()).Connected)
		{
			return false;
		}
		if (WeatherConnected != ((DeviceInfo)((IDeviceMediator<IWeatherDataVM, IWeatherDataConsumer, WeatherDataInfo>)(object)WeatherDataMediator).GetInfo()).Connected)
		{
			return false;
		}
		return true;
	}

	private static void GuiderMediator_GuideEvent(object sender, IGuideStep e)
	{
		if (((DeviceInfo)((IDeviceMediator<IGuiderVM, IGuiderConsumer, GuiderInfo>)(object)GuiderMediator).GetInfo()).Connected && ((IDeviceMediator<IGuiderVM, IGuiderConsumer, GuiderInfo>)(object)GuiderMediator).GetDevice() is PHD2Guider)
		{
			PhdEventGuideStep val = (e as PhdEventGuideStep);
			if (val != null)
			{
				HFD = val.HFD;
				StarMass = val.StarMass;
				SNR = val.SNR;
			}
		}
	}

	public static void LogOnce(string message)
	{
		if (!LoggedOnce.Contains(message))
		{
			Logger.Warning(message);
			LoggedOnce.Add(message);
		}
	}

	private static void AddSymbol(List<string> i, string token, object value)
	{
		AddSymbol(i, token, value, null, silent: false);
	}

	private static void AddSymbol(List<string> i, string token, object value, string[] values)
	{
		AddSymbol(i, token, value, values, silent: false);
	}

	private static void AddSymbol(List<string> i, string token, object value, string[] values, bool silent)
	{
		try
		{
			SwitchWeatherKeys.TryAdd(token, value);
			Logger.Trace("Adding key " + token + " with value " + value);
		}
		catch (Exception ex)
		{
			Logger.Error(ex);
		}
		if (silent)
		{
			return;
		}
		StringBuilder stringBuilder = new StringBuilder(token);
		try
		{
			stringBuilder.Append(": ");
			if (values != null)
			{
				stringBuilder.Append(values[(int)value + 1]);
			}
			else if (value is double value2)
			{
				stringBuilder.Append(Math.Round(value2, 2));
			}
			else if (value is long value3)
			{
				stringBuilder.Append(Expr.ExprValueString(value3));
			}
			else if (value is int value4)
			{
				stringBuilder.Append(value4);
			}
			else
			{
				stringBuilder.Append("'" + value.ToString() + "'");
			}
			i.Add(stringBuilder.ToString());
			if (values == null)
			{
				return;
			}
			for (int j = 0; j < values.Length; j++)
			{
				if (values[j] != null)
				{
					SwitchWeatherKeys.TryAdd(values[j], j - 1);
				}
			}
		}
		catch (Exception ex2)
		{
			i.Add("Error adding " + token);
			Logger.Warning("Exception (" + ex2.Message + "): " + token + ", " + value?.ToString() + ", " + values);
		}
	}

	private static void NoTarget(List<string> i)
	{
		AddSymbol(i, "TargetValid", 0, null, silent: false);
		AddSymbol(i, "TargetRA", 0, null, silent: true);
		AddSymbol(i, "TargetDec", 0, null, silent: true);
		AddSymbol(i, "TargetName", "", null, silent: true);
	}

	public static Task UpdateSwitchWeatherData()
	{
		lock (SYMBOL_LOCK)
		{
			List<string> list = new List<string>();
			SwitchWeatherKeys = new Keys();
			string text = null;
			ISequenceItem runningItem = WhenPlugin.GetRunningItem();
			InputTarget val = null;
			if (runningItem != null && ((IDroppable)runningItem).Parent != null)
			{
				val = DSOTarget.FindTarget(((IDroppable)runningItem).Parent);
				if (val != null)
				{
					text = val.TargetName;
					LastTarget = val;
					LastTargetName = text;
				}
			}
			if (text == null)
			{
				text = LastTargetName;
				val = LastTarget;
			}
			if (text != null && text.Length > 0)
			{
				if (val != null && val.InputCoordinates != null)
				{
					Coordinates coordinates = val.InputCoordinates.Coordinates;
					if (coordinates.RA != 0.0 && coordinates.Dec != 0.0)
					{
						AddSymbol(list, "TargetRA", coordinates.RA);
						AddSymbol(list, "TargetDec", coordinates.Dec);
						AddSymbol(list, "TargetValid", 1);
						AddSymbol(list, "TargetName", text);
						AddSymbol(list, "TargetRotation", val.PositionAngle);
					}
					else
					{
						NoTarget(list);
					}
				}
				else
				{
					NoTarget(list);
				}
			}
			else
			{
				NoTarget(list);
			}
			foreach (KeyValuePair<string, object> messageKey in MessageKeys)
			{
				VariableMessage variableMessage = (VariableMessage)messageKey.Value;
				AddSymbol(list, messageKey.Key, variableMessage.value);
			}
			if (Observer == null)
			{
				Observer = new ObserverInfo
				{
					Latitude = ProfileService.ActiveProfile.AstrometrySettings.Latitude,
					Longitude = ProfileService.ActiveProfile.AstrometrySettings.Longitude
				};
			}
			NOVAS.SkyPosition sunPosition = AstroUtil.GetSunPosition(DateTime.Now, AstroUtil.GetJulianDate(DateTime.Now), Observer);
			TopocentricCoordinates val2 = new Coordinates(sunPosition.RA, sunPosition.Dec, Epoch.JNOW, Coordinates.RAType.Hours).Transform(Angle.ByDegree(Observer.Latitude), Angle.ByDegree(Observer.Longitude));
			AddSymbol(list, "MoonAltitude", AstroUtil.GetMoonAltitude(DateTime.UtcNow, Observer));
			AddSymbol(list, "MoonIllumination", AstroUtil.GetMoonIllumination(DateTime.Now));
			AddSymbol(list, "SunAltitude", val2.Altitude.Degree);
			AddSymbol(list, "SunAzimuth", val2.Azimuth.Degree);
			double num = AstroUtil.GetLocalSiderealTimeNow(ProfileService.ActiveProfile.AstrometrySettings.Longitude);
			if (num < 0.0)
			{
				num = AstroUtil.EuclidianModulus(num, 24.0);
			}
			AddSymbol(list, "LocalSiderealTime", num);
			double num2 = Math.Floor((DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds);
			AddSymbol(list, "TIME", num2);
			AddSymbol(list, "EXITCODE", LastExitCode);
			TelescopeInfo info = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)TelescopeMediator).GetInfo();
			TelescopeConnected = ((DeviceInfo)info).Connected;
			if (TelescopeConnected)
			{
				AddSymbol(list, "Altitude", info.Altitude);
				AddSymbol(list, "Azimuth", info.Azimuth);
				AddSymbol(list, "AtPark", info.AtPark);
				Coordinates val3 = info.Coordinates.Transform(Epoch.J2000);
				AddSymbol(list, "RightAscension", val3.RA);
				AddSymbol(list, "Declination", val3.Dec);
				AddSymbol(list, "SideOfPier", (int)info.SideOfPier, PierConstants);
			}
			SafetyMonitorInfo info2 = ((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)SafetyMonitorMediator).GetInfo();
			SafetyConnected = ((DeviceInfo)info2).Connected;
			if (SafetyConnected)
			{
				AddSymbol(list, "IsSafe", info2.IsSafe);
			}
			else
			{
				AddSymbol(list, "IsSafe", false);
			}
			string roofStatus = WhenPluginObject.RoofStatus;
			string roofOpenString = WhenPluginObject.RoofOpenString;
			if (roofStatus != null && roofStatus.Length > 0 && roofOpenString != null && roofOpenString.Length > 0)
			{
				int num3 = 0;
				try
				{
					if (File.ReadLines(roofStatus).Last().ToLower()
						.Contains(roofOpenString.ToLower()))
					{
						num3 = 1;
					}
					lastValidRoofStatus = num3;
					invalidRoofStatusCount = 0;
				}
				catch (Exception ex)
				{
					Logger.Warning("Roof status, error: " + ex.Message);
					if (++invalidRoofStatusCount > 4)
					{
						Logger.Warning("Four consecutive roof status errors, reporting status 2");
						num3 = 2;
					}
					else
					{
						Logger.Warning("Roof status error #" + invalidRoofStatusCount + ", reporting status " + lastValidRoofStatus + " for now");
						num3 = lastValidRoofStatus;
					}
				}
				AddSymbol(list, "RoofStatus", num3, RoofConstants);
			}
			FocuserInfo info3 = ((IDeviceMediator<IFocuserVM, IFocuserConsumer, FocuserInfo>)(object)FocuserMediator).GetInfo();
			FocuserConnected = ((DeviceInfo)info3).Connected;
			if (info3 != null && FocuserConnected)
			{
				AddSymbol(list, "FocuserPosition", info3.Position);
				AddSymbol(list, "FocuserTemperature", info3.Temperature);
			}
			CameraInfo info4 = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)CameraMediator).GetInfo();
			CameraConnected = ((DeviceInfo)info4).Connected;
			if (CameraConnected)
			{
				AddSymbol(list, "SensorTemp", info4.Temperature);
				SwitchWeatherKeys.Add("camera__PixelSize", info4.PixelSize);
				SwitchWeatherKeys.Add("camera__XSize", info4.XSize);
				SwitchWeatherKeys.Add("camera__YSize", info4.YSize);
				SwitchWeatherKeys.Add("camera__CoolerPower", info4.CoolerPower);
				SwitchWeatherKeys.Add("camera__CoolerOn", info4.CoolerOn);
				SwitchWeatherKeys.Add("telescope__FocalLength", ProfileService.ActiveProfile.TelescopeSettings.FocalLength);
			}
			DomeInfo info5 = ((IDeviceMediator<IDomeVM, IDomeConsumer, DomeInfo>)(object)DomeMediator).GetInfo();
			DomeConnected = ((DeviceInfo)info5).Connected;
			if (DomeConnected)
			{
				AddSymbol(list, "ShutterStatus", (int)info5.ShutterStatus, ShutterConstants);
				AddSymbol(list, "DomeAzimuth", info5.Azimuth);
			}
			FlatDeviceInfo info6 = ((IDeviceMediator<IFlatDeviceVM, IFlatDeviceConsumer, FlatDeviceInfo>)(object)FlatMediator).GetInfo();
			FlatConnected = ((DeviceInfo)info6).Connected;
			if (FlatConnected)
			{
				AddSymbol(list, "CoverState", (int)info6.CoverState, CoverConstants);
			}
			RotatorInfo info7 = ((IDeviceMediator<IRotatorVM, IRotatorConsumer, RotatorInfo>)(object)RotatorMediator).GetInfo();
			RotatorConnected = ((DeviceInfo)info7).Connected;
			if (RotatorConnected)
			{
				AddSymbol(list, "RotatorPosition", info7.MechanicalPosition);
			}
			FilterWheelInfo info8 = ((IDeviceMediator<IFilterWheelVM, IFilterWheelConsumer, FilterWheelInfo>)(object)FilterWheelMediator).GetInfo();
			FilterWheelConnected = ((DeviceInfo)info8).Connected;
			if (FilterWheelConnected)
			{
				foreach (FilterInfo item in (Collection<FilterInfo>)ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters)
				{
					try
					{
						SwitchWeatherKeys.Add("Filter_" + RemoveSpecialCharacters(item.Name), item.Position);
					}
					catch (Exception)
					{
						LogOnce("Exception trying to add filter '" + item.Name + "' in UpdateSwitchWeatherData");
					}
				}
				if (info8.SelectedFilter != null)
				{
					SwitchWeatherKeys.Add("CurrentFilter", info8.SelectedFilter.Position);
					list.Add("CurrentFilter: Filter_" + RemoveSpecialCharacters(info8.SelectedFilter.Name));
				}
			}
			SwitchInfo info9 = ((IDeviceMediator<ISwitchVM, ISwitchConsumer, SwitchInfo>)(object)SwitchMediator).GetInfo();
			SwitchConnected = ((DeviceInfo)info9).Connected;
			if (SwitchConnected)
			{
				foreach (ISwitch readonlySwitch in info9.ReadonlySwitches)
				{
					string text2 = RemoveSpecialCharacters(readonlySwitch.Name);
					SwitchWeatherKeys.TryAdd(text2, readonlySwitch.Value);
					list.Add("G: " + text2 + ": " + readonlySwitch.Value);
				}
				foreach (IWritableSwitch writableSwitch in info9.WritableSwitches)
				{
					string text3 = RemoveSpecialCharacters(((ISwitch)writableSwitch).Name);
					SwitchWeatherKeys.TryAdd(text3, ((ISwitch)writableSwitch).Value);
					list.Add("S: " + text3 + ": " + ((ISwitch)writableSwitch).Value);
				}
			}
			WeatherDataInfo info10 = ((IDeviceMediator<IWeatherDataVM, IWeatherDataConsumer, WeatherDataInfo>)(object)WeatherDataMediator).GetInfo();
			WeatherConnected = ((DeviceInfo)info10).Connected;
			if (WeatherConnected)
			{
				string[] weatherData = WeatherData;
				foreach (string text4 in weatherData)
				{
					double num4 = ObjectExtensions.TryGetPropertyValue<double>((object)info10, text4, double.NaN);
					if (!double.IsNaN(num4))
					{
						num4 = Math.Round(num4, 2);
						string text5 = RemoveSpecialCharacters(text4);
						SwitchWeatherKeys.TryAdd(text5, num4);
						list.Add("W: " + text5 + ": " + num4);
					}
				}
			}
			Keys lastImageResults = TakeExposure.LastImageResults;
			if (lastImageResults != null)
			{
				foreach (KeyValuePair<string, object> item2 in lastImageResults)
				{
					SwitchWeatherKeys.TryAdd(item2.Key, item2.Value);
					object obj = item2.Value;
					if (obj is double value)
					{
						obj = Math.Round(value, 2);
					}
					if (!item2.Key.Contains("__"))
					{
						list.Add(item2.Key + ": " + obj);
					}
				}
			}
			else
			{
				SwitchWeatherKeys.TryAdd("HFR", double.NaN);
				SwitchWeatherKeys.TryAdd("StarCount", double.NaN);
				SwitchWeatherKeys.TryAdd("FWHM", double.NaN);
				SwitchWeatherKeys.TryAdd("Eccentricity", double.NaN);
			}
			Switches = list;
			WhenPluginDockable.UpdateData();
			return Task.CompletedTask;
		}
	}
}
