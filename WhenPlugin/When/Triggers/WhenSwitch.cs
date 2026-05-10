using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading.Tasks;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces.Mediator;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>When-style trigger gated on a switch device's value crossing an expression-evaluated threshold.</summary>
[ExportMetadata("Name", "When")]
[ExportMetadata("Description", "Runs a customizable set of instructions when the specified Expression is true.")]
[ExportMetadata("Icon", "ShieldSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class WhenSwitch : When, IValidatable, ITrueFalse
{
	private bool iOnceOnly;

	private Expr _IfExpr;

	public ICameraConsumer cameraConsumer { get; set; }

	public bool Disabled { get; set; }

	[JsonProperty]
	public bool OnceOnly
	{
		get
		{
			return iOnceOnly;
		}
		set
		{
			iOnceOnly = value;
			this.RaisePropertyChanged("OnceOnly");
		}
	}

	[JsonProperty]
	public string Predicate
	{
		get
		{
			return null;
		}
		set
		{
			IfExpr.Expression = value;
			this.RaisePropertyChanged("IfExpr");
		}
	}

	[JsonProperty]
	public Expr IfExpr
	{
		get
		{
			return _IfExpr;
		}
		set
		{
			_IfExpr = value;
			this.RaisePropertyChanged("IfExpr");
		}
	}

	public override bool AllowMultiplePerSet => true;

	public IList<string> Switches { get; set; }

	[ImportingConstructor]
	public WhenSwitch(ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator, IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator, IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator)
		: base(safetyMediator, sequenceMediator, applicationStatusMediator, switchMediator, weatherMediator, cameraMediator, telescopeMediator)
	{
		IfExpr = new Expr((ISequenceEntity)this);
	}

	protected WhenSwitch(WhenSwitch cloneMe)
		: base(cloneMe.safetyMediator, cloneMe.sequenceMediator, cloneMe.applicationStatusMediator, cloneMe.switchMediator, cloneMe.weatherMediator, cloneMe.cameraMediator, cloneMe.telescopeMediator)
	{
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceTrigger)cloneMe);
			IfExpr = new Expr((ISequenceEntity)this, cloneMe.IfExpr.Expression);
			base.Instructions = cloneMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = cloneMe.Name;
			((SequenceItem)base.Instructions).Icon = cloneMe.Icon;
			Predicate = cloneMe.Predicate;
			OnceOnly = cloneMe.OnceOnly;
			base.Interrupt = cloneMe.Interrupt;
		}
	}

	public string ValidateConstant(double temp)
	{
		if ((int)temp == 0)
		{
			return "False";
		}
		if ((int)temp == 1)
		{
			return "True";
		}
		return string.Empty;
	}

	public override object Clone()
	{
		return new WhenSwitch(this);
	}

	protected bool IsActive()
	{
		if (ItemUtility.IsInRootContainer(this.Parent) && (int)((ISequenceEntity)this.Parent).Status == 1)
		{
			return (int)this.Status != 5;
		}
		return false;
	}

	public override bool Check()
	{
		Logger.Trace("When Check " + whenId + ", Expr = " + (object)IfExpr);
		if (Disabled)
		{
			Logger.Trace("Check = TRUE (Disabled)");
			return true;
		}
		Symbol.UpdateSwitchWeatherData();
		if (IfExpr.ImageVolatile)
		{
			Logger.Trace("ImageVolatile");
			while (TakeExposure.LastImageProcessTime < TakeExposure.LastExposureTIme)
			{
				Logger.Info("Waiting 250ms for processing...");
				Task.Delay(250);
			}
			Logger.Trace("ImageVolatile, new data");
		}
		IfExpr.Evaluate();
		if (!string.Equals(IfExpr.ValueString, "0", StringComparison.OrdinalIgnoreCase) && IfExpr.Error == null)
		{
			Logger.Trace("Check = FALSE");
			return false;
		}
		Logger.Info("When Check = TRUE, Expr = " + (object)IfExpr);
		return true;
	}

	public override string ToString()
	{
		return $"Trigger: {"When"} Expression: {IfExpr.Expression} Value: {IfExpr.ValueString}";
	}

	public new bool Validate()
	{
		CommonValidate();
		List<string> list = new List<string>();
		Expr.AddExprIssues(list, IfExpr);
		Switches = Symbol.GetSwitches();
		this.RaisePropertyChanged("Switches");
		base.Issues = list;
		return list.Count == 0;
	}
}
