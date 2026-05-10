using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Interfaces;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Looping condition: parent container repeats while the boolean expression evaluates to true.</summary>
[ExportMetadata("Name", "Loop While")]
[ExportMetadata("Description", "Loops while the specified expression is not false.")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceCondition))]
[JsonObject(MemberSerialization.OptIn)]
public class LoopWhile : SequenceCondition, IValidatable, ITrueFalse
{
	private Expr _PredicateExpr;

	private bool Debugging;

	[JsonProperty]
	public string Predicate
	{
		get
		{
			return null;
		}
		set
		{
			PredicateExpr.Expression = value;
			this.RaisePropertyChanged("PredicateExpr");
		}
	}

	[JsonProperty]
	public Expr PredicateExpr
	{
		get
		{
			return _PredicateExpr;
		}
		set
		{
			_PredicateExpr = value;
			this.RaisePropertyChanged("PredicateExpr");
		}
	}

	public IList<string> Issues { get; set; }

	public IList<string> Switches { get; set; }

	[ImportingConstructor]
	public LoopWhile()
	{
		this.ConditionWatchdog = (IConditionWatchdog)new ConditionWatchdog(InterruptWhenFails, TimeSpan.FromSeconds(5.0));
		PredicateExpr = new Expr((ISequenceEntity)this);
	}

	public LoopWhile(LoopWhile copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceCondition)copyMe);
		}
	}

	public override object Clone()
	{
		LoopWhile loopWhile = new LoopWhile(this);
		loopWhile.PredicateExpr = new Expr((ISequenceEntity)loopWhile, PredicateExpr.Expression);
		return loopWhile;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"LoopWhile"}, Predicate: {PredicateExpr.Expression}";
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		PredicateExpr.Validate(list);
		Switches = Symbol.GetSwitches();
		this.RaisePropertyChanged("Switches");
		Expr.AddExprIssues(list, PredicateExpr);
		Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	private void LogInfo(string str)
	{
		if (Debugging)
		{
			Logger.Info(str);
		}
	}

	public override bool Check(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (string.IsNullOrEmpty(PredicateExpr.Expression))
		{
			throw new SequenceEntityFailedException("LoopWhile, PredicateExpr is null or empty");
		}
		if (!Symbol.SwitchWeatherConnectionStatusCurrent())
		{
			Symbol.UpdateSwitchWeatherData();
		}
		PredicateExpr.Evaluate();
		if (PredicateExpr.Error != null)
		{
			throw new SequenceEntityFailedException(PredicateExpr.Error);
		}
		try
		{
			foreach (KeyValuePair<string, object> parameter in PredicateExpr.Parameters)
			{
				_ = parameter;
			}
		}
		catch (Exception)
		{
		}
		if (!string.Equals(PredicateExpr.ValueString, "0", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return false;
	}

	public override void AfterParentChanged()
	{
		if (this.Parent == null)
		{
			this.SequenceBlockTeardown();
		}
		else if ((int)((ISequenceEntity)this.Parent).Status == 1)
		{
			this.SequenceBlockInitialize();
		}
		PredicateExpr.Evaluate();
	}

	public override void SequenceBlockTeardown()
	{
		try
		{
			IConditionWatchdog conditionWatchdog = this.ConditionWatchdog;
			if (conditionWatchdog != null)
			{
				conditionWatchdog.Cancel();
			}
		}
		catch
		{
		}
	}

	public override void SequenceBlockInitialize()
	{
		IConditionWatchdog conditionWatchdog = this.ConditionWatchdog;
		if (conditionWatchdog != null)
		{
			conditionWatchdog.Start();
		}
	}

	private async Task InterruptWhenFails()
	{
		if (!this.Check((ISequenceItem)null, (ISequenceItem)null) && this.Parent != null && ItemUtility.IsInRootContainer(this.Parent) && (int)((ISequenceEntity)this.Parent).Status == 1 && (int)this.Status != 5)
		{
			Logger.Info("Expression returned false - Interrupting current Instruction Set");
			await this.Parent.Interrupt();
		}
	}
}
