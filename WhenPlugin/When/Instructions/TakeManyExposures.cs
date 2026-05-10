using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Loops the Powerups TakeExposure N times, where N is an expression.</summary>
[ExportMetadata("Name", "Take Many Exposures +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Imaging_TakeManyExposures_Description")]
[ExportMetadata("Icon", "CameraSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class TakeManyExposures : SequentialContainer, IImmutableContainer
{
	private InstructionErrorBehavior errorBehavior;

	private int attempts = 1;

	[JsonProperty]
	public override InstructionErrorBehavior ErrorBehavior
	{
		get
		{
			return errorBehavior;
		}
		set
		{
			errorBehavior = value;
			foreach (ISequenceItem item in this.Items)
			{
				item.ErrorBehavior = errorBehavior;
			}
			this.RaisePropertyChanged("ErrorBehavior");
		}
	}

	[JsonProperty]
	public override int Attempts
	{
		get
		{
			return attempts;
		}
		set
		{
			if (value <= 0)
			{
				return;
			}
			attempts = value;
			foreach (ISequenceItem item in this.Items)
			{
				item.Attempts = attempts;
			}
			this.RaisePropertyChanged("Attempts");
		}
	}

	[JsonProperty]
	public Expr IterExpr { get; set; }

	public int IterationCount
	{
		get
		{
			ISequenceCondition obj = this.Conditions[0];
			return ((LoopCondition)((obj is LoopCondition) ? obj : null)).Iterations;
		}
		set
		{
			if (this.Conditions.Count != 0)
			{
				ISequenceCondition obj = this.Conditions[0];
				((LoopCondition)((obj is LoopCondition) ? obj : null)).Iterations = value;
			}
		}
	}

	[JsonProperty]
	public string IterationsExpr
	{
		get
		{
			return null;
		}
		set
		{
			IterExpr.Expression = value;
		}
	}

	[OnDeserializing]
	public void OnDeserializing(StreamingContext context)
	{
		this.Items.Clear();
		this.Conditions.Clear();
		this.Triggers.Clear();
	}

	[ImportingConstructor]
	public TakeManyExposures(IProfileService profileService, ICameraMediator cameraMediator, IImagingMediator imagingMediator, IImageSaveMediator imageSaveMediator, IImageHistoryVM imageHistoryVM)
		: this(null, new TakeExposure(profileService, cameraMediator, imagingMediator, imageSaveMediator, imageHistoryVM), new LoopCondition
		{
			Iterations = 1
		})
	{
		IterExpr = new Expr((ISequenceEntity)this);
	}

	private TakeManyExposures(TakeManyExposures cloneMe, TakeExposure takeExposure, LoopCondition loopCondition)
	{
		this.Add((ISequenceItem)takeExposure);
		this.Add((ISequenceCondition)loopCondition);
		this.IsExpanded = false;
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceItem)cloneMe);
			IterExpr = new Expr((ISequenceEntity)this, cloneMe.IterExpr.Expression, "Integer", SetIterationCount, 1.0);
		}
	}

	public TakeExposure GetTakeExposure()
	{
		return this.Items[0] as TakeExposure;
	}

	public LoopCondition GetLoopCondition()
	{
		ISequenceCondition obj = this.Conditions[0];
		return (obj as LoopCondition);
	}

	public void SetIterationCount(Expr expr)
	{
		if (expr.Value < 0.0)
		{
			expr.Error = "Must not be negative";
		}
		else
		{
			IterationCount = (int)expr.Value;
		}
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		IterExpr.Evaluate();
	}

	public override bool Validate()
	{
		bool flag = GetTakeExposure().Validate();
		IList<string> issues = GetTakeExposure().Issues;
		Expr.AddExprIssues(issues, IterExpr);
		this.Issues = issues;
		this.RaisePropertyChanged("Issues");
		if (flag)
		{
			return this.Issues.Count == 0;
		}
		return false;
	}

	public override object Clone()
	{
		return new TakeManyExposures(this, (TakeExposure)((SequenceItem)GetTakeExposure()).Clone(), (LoopCondition)((SequenceCondition)GetLoopCondition()).Clone());
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return ((SequenceItem)GetTakeExposure()).GetEstimatedDuration();
	}

	public override Task Interrupt()
	{
		ISequenceContainer parent = this.Parent;
		if (parent == null)
		{
			return null;
		}
		return parent.Interrupt();
	}
}
