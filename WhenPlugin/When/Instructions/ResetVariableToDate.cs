using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility.DateTimeProvider;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Resets a Powerups variable to a date computed by NINA's date-time providers (e.g., dusk, dawn).</summary>
[ExportMetadata("Name", "Set Variable to Time")]
[ExportMetadata("Description", "If the variable has been previously defined, its value will become the result of the specified expression")]
[ExportMetadata("Icon", "VariableSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class ResetVariableToDate : SequenceItem, IValidatable
{
	private IList<IDateTimeProvider> dateTimeProviders;

	private IDateTimeProvider selectedProvider;

	private int hours;

	private int minutes;

	private int minutesOffset;

	private int seconds;

	private Expr _Expr;

	private string variable;

	private IList<string> issues = new List<string>();

	private bool timeDeterminedSuccessfully;

	private DateTime lastReferenceDate;

	[JsonProperty]
	public Expr Expr
	{
		get
		{
			return _Expr;
		}
		set
		{
			_Expr = value;
			this.RaisePropertyChanged("Expr");
		}
	}

	[JsonProperty]
	public string Variable
	{
		get
		{
			return variable;
		}
		set
		{
			if (!(value == variable))
			{
				variable = value;
				this.RaisePropertyChanged("Variable");
			}
		}
	}

	public IList<string> Issues
	{
		get
		{
			return issues;
		}
		set
		{
			issues = value;
			this.RaisePropertyChanged("Issues");
		}
	}

	public IList<IDateTimeProvider> DateTimeProviders
	{
		get
		{
			return dateTimeProviders;
		}
		set
		{
			dateTimeProviders = value;
			this.RaisePropertyChanged("DateTimeProviders");
		}
	}

	public bool HasFixedTimeProvider
	{
		get
		{
			if (selectedProvider != null)
			{
				return !(selectedProvider is NINA.Sequencer.Utility.DateTimeProvider.TimeProvider);
			}
			return false;
		}
	}

	[JsonProperty]
	public IDateTimeProvider SelectedProvider
	{
		get
		{
			return selectedProvider;
		}
		set
		{
			selectedProvider = value;
			if (selectedProvider != null)
			{
				UpdateTime();
				this.RaisePropertyChanged("SelectedProvider");
				this.RaisePropertyChanged("HasFixedTimeProvider");
			}
		}
	}

	public string TimeString { get; set; } = "Not Set";

	[JsonProperty]
	public int Hours
	{
		get
		{
			return hours;
		}
		set
		{
			hours = value;
			this.RaisePropertyChanged("Hours");
			Validate();
		}
	}

	[JsonProperty]
	public int Minutes
	{
		get
		{
			return minutes;
		}
		set
		{
			minutes = value;
			this.RaisePropertyChanged("Minutes");
			Validate();
		}
	}

	[JsonProperty]
	public int MinutesOffset
	{
		get
		{
			return minutesOffset;
		}
		set
		{
			minutesOffset = value;
			UpdateTime();
			this.RaisePropertyChanged("MinutesOffset");
		}
	}

	[JsonProperty]
	public int Seconds
	{
		get
		{
			return seconds;
		}
		set
		{
			seconds = value;
			this.RaisePropertyChanged("Seconds");
			Validate();
		}
	}

	public ICustomDateTime DateTime { get; set; }

	[JsonProperty]
	public string CValueExpr
	{
		get
		{
			return null;
		}
		set
		{
			Expr.Expression = value;
			this.RaisePropertyChanged("Expr.Expression");
		}
	}

	[ImportingConstructor]
	public ResetVariableToDate(IList<IDateTimeProvider> dateTimeProviders)
	{
		this.Icon = this.Icon;
		Expr = new Expr((ISequenceEntity)this);
		DateTime = (ICustomDateTime)new SystemDateTime();
		DateTimeProviders = dateTimeProviders;
		SelectedProvider = DateTimeProviders?.FirstOrDefault();
	}

	public ResetVariableToDate(IList<IDateTimeProvider> dateTimeProviders, IDateTimeProvider selectedProvider)
	{
		DateTime = (ICustomDateTime)new SystemDateTime();
		DateTimeProviders = dateTimeProviders;
		SelectedProvider = selectedProvider;
	}

	public ResetVariableToDate(ResetVariableToDate copyMe)
		: this(copyMe.DateTimeProviders, copyMe.SelectedProvider)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
		}
	}

	public override object Clone()
	{
		ResetVariableToDate resetVariableToDate = new ResetVariableToDate(this);
		resetVariableToDate.Expr = new Expr((ISequenceEntity)resetVariableToDate, Expr.Expression);
		resetVariableToDate.Variable = Variable;
		return resetVariableToDate;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (Issues.Count != 0)
		{
			throw new SequenceEntityFailedException("The instruction is invalid");
		}
		Symbol symbol = Symbol.FindSymbol(Variable, this.Parent);
		if (symbol == null || !(symbol is SetVariable))
		{
			throw new SequenceEntityFailedException("The symbol isn't found or isn't a Variable");
		}
		if (Expr.Error != null)
		{
			throw new SequenceEntityFailedException("The value of the expression '" + Expr.Expression + "' was invalid");
		}
		if (!(symbol is SetVariable { Executed: not false }))
		{
			throw new SequenceEntityFailedException("The Variable definition has not been executed");
		}
		Symbol.UpdateSwitchWeatherData();
		Expr.Evaluate();
		symbol.Definition = Expr.Value.ToString();
		return Task.CompletedTask;
	}

	private bool IsAttachedToRoot()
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

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		UpdateTime();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"ResetVariable"}, Variable: {variable}, Expr: {Expr}";
	}

	private void UpdateTime()
	{
		try
		{
			lastReferenceDate = NighttimeCalculator.GetReferenceDate(DateTime.Now);
			if (HasFixedTimeProvider)
			{
				DateTime dateTime = SelectedProvider.GetDateTime((ISequenceEntity)this) + TimeSpan.FromMinutes(MinutesOffset);
				Hours = dateTime.Hour;
				Minutes = dateTime.Minute;
				Seconds = dateTime.Second;
				Expr.Value = ((DateTimeOffset)dateTime).ToUnixTimeSeconds();
				TimeString = Expr.ValueString;
				this.RaisePropertyChanged("Expr.Value");
				this.RaisePropertyChanged("Expr.ValueString");
				this.RaisePropertyChanged("Expr");
				this.RaisePropertyChanged("TimeString");
			}
			timeDeterminedSuccessfully = true;
		}
		catch (Exception)
		{
			timeDeterminedSuccessfully = false;
			Validate();
		}
	}

	public bool Validate()
	{
		if (!IsAttachedToRoot())
		{
			return true;
		}
		List<string> list = new List<string>();
		if (Variable == null || Variable.Length == 0)
		{
			list.Add("The variable and new value expression must both be specified");
		}
		else if (Variable.Length > 0 && !Regex.IsMatch(Variable, Symbol.VALID_SYMBOL))
		{
			list.Add("'" + Variable + "' is not a legal Variable name");
		}
		else
		{
			Symbol symbol = Symbol.FindSymbol(Variable, this.Parent);
			if (symbol == null)
			{
				list.Add("The Variable '" + Variable + "' is not in scope.");
			}
			else if (symbol is SetConstant)
			{
				list.Add("The symbol '" + Variable + "' is a Constant and may not be used with this instruction");
			}
		}
		if (HasFixedTimeProvider)
		{
			DateTime referenceDate = NighttimeCalculator.GetReferenceDate(DateTime.Now);
			if (lastReferenceDate != referenceDate)
			{
				UpdateTime();
			}
		}
		else
		{
			DateTime dateTime = System.DateTime.Today.AddHours(Hours).AddMinutes(Minutes).AddSeconds(Seconds);
			Expr.Value = ((DateTimeOffset)dateTime).ToUnixTimeSeconds();
			TimeString = Expr.ValueString;
			this.RaisePropertyChanged("Expr");
			this.RaisePropertyChanged("TimeString");
		}
		if (!timeDeterminedSuccessfully)
		{
			list.Add(Loc.Instance["LblSelectedTimeSourceInvalid"]);
		}
		Expr.Evaluate();
		Issues = list;
		return Issues.Count == 0;
	}
}
