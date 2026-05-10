using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger gated by an arbitrary boolean expression — fires when the predicate transitions to true.</summary>
[ExportMetadata("Name", "Conditional Trigger")]
[ExportMetadata("Description", "The specified trigger will only be active when the Expression is true.")]
[ExportMetadata("Icon", "WandSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class ConditionalTrigger : SequenceTrigger, IValidatable, ITrueFalse
{
	private static object lockObj = new object();

	private Expr _IfExpr;

	private IList<string> issues = new List<string>();

	public override bool AllowMultiplePerSet => true;

	public ICommand DropIntoDIYTriggersCommand { get; set; }

	public bool InFlight { get; set; }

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

	public IList<string> Issues
	{
		get
		{
			return issues;
		}
		set
		{
			issues = ImmutableList.CreateRange(value);
			this.RaisePropertyChanged("Issues");
		}
	}

	[ImportingConstructor]
	public ConditionalTrigger()
	{
		DropIntoDIYTriggersCommand = new RelayCommand<DropIntoParameters>(DropInSequenceTrigger, false);
		IfExpr = new Expr((ISequenceEntity)this);
	}

	public ConditionalTrigger(ConditionalTrigger copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceTrigger)copyMe);
			this.TriggerRunner = (SequentialContainer)((SequenceItem)copyMe.TriggerRunner).Clone();
			IfExpr = new Expr((ISequenceEntity)this, copyMe.IfExpr.Expression);
		}
	}

	public override object Clone()
	{
		return new ConditionalTrigger(this);
	}

	private void DropInSequenceTrigger(DropIntoParameters parameters)
	{
		lock (lockObj)
		{
			IDroppable source = parameters.Source;
			ISequenceTrigger val = (source as ISequenceTrigger);
			ISequenceTrigger val2 = (ISequenceTrigger)((((IDroppable)val).Parent == null || parameters.Duplicate) ? ((object)(ISequenceTrigger)((ICloneable)val).Clone()) : ((object)val));
			if (val2 is ConditionalTrigger)
			{
				return;
			}
			if ((object)((IDroppable)val2).Parent != this.TriggerRunner)
			{
				ISequenceContainer parent = ((IDroppable)val2).Parent;
				if (parent != null)
				{
					parent.Remove(val2);
				}
				((IDroppable)val2).AttachNewParent((ISequenceContainer)this.TriggerRunner);
			}
			((SequenceContainer)this.TriggerRunner).Triggers.Clear();
			((SequenceContainer)this.TriggerRunner).Triggers.Add(val2);
		}
	}

	public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		InFlight = true;
		((SequenceItem)this.TriggerRunner).AttachNewParent(context);
		try
		{
			if (((SequenceContainer)this.TriggerRunner).Triggers.Count > 0)
			{
				await ((SequenceContainer)this.TriggerRunner).Triggers[0].Run(context, progress, token);
			}
		}
		finally
		{
			InFlight = false;
			ISequenceContainer parent = ((SequenceItem)this.TriggerRunner).Parent;
			if (parent != null)
			{
				parent.Remove((ISequenceItem)this.TriggerRunner);
			}
			((SequenceItem)this.TriggerRunner).AttachNewParent(this.Parent);
		}
	}

	private bool SkipTrigger()
	{
		Symbol.UpdateSwitchWeatherData();
		IfExpr.Evaluate();
		if (string.Equals(IfExpr.ValueString, "0", StringComparison.OrdinalIgnoreCase))
		{
			return IfExpr.Error == null;
		}
		return false;
	}

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (InFlight || SkipTrigger())
		{
			return false;
		}
		if (((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() == null)
		{
			return false;
		}
		return ((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault().ShouldTrigger(previousItem, nextItem);
	}

	public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (InFlight || SkipTrigger())
		{
			return false;
		}
		if (((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() == null)
		{
			return false;
		}
		return ((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault().ShouldTriggerAfter(previousItem, nextItem);
	}

	public override void SequenceBlockInitialize()
	{
		if (!InFlight && ((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() != null)
		{
			((ISequenceEntity)((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault()).SequenceBlockInitialize();
		}
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		foreach (ISequenceTrigger trigger in ((SequenceContainer)this.TriggerRunner).Triggers)
		{
			if (((IDroppable)trigger).Parent == null)
			{
				((IDroppable)trigger).AttachNewParent((ISequenceContainer)this.TriggerRunner);
			}
		}
		foreach (ISequenceItem item in ((SequenceContainer)this.TriggerRunner).Items)
		{
			if (((IDroppable)item).Parent == null)
			{
				((IDroppable)item).AttachNewParent((ISequenceContainer)this.TriggerRunner);
			}
		}
		((SequenceItem)this.TriggerRunner).AttachNewParent(this.Parent);
		IfExpr.Validate();
	}

	public virtual bool Validate()
	{
		if (this.TriggerRunner == null)
		{
			return true;
		}
		foreach (ISequenceTrigger trigger in ((SequenceContainer)this.TriggerRunner).Triggers)
		{
			IValidatable val = (trigger as IValidatable);
			if (val != null)
			{
				val.Validate();
			}
		}
		foreach (ISequenceItem item in ((SequenceContainer)this.TriggerRunner).Items)
		{
			IValidatable val2 = (item as IValidatable);
			if (val2 != null)
			{
				val2.Validate();
			}
		}
		IfExpr.Validate();
		IList<string> list = new List<string>();
		Expr.AddExprIssues(list, IfExpr);
		if (((SequenceContainer)this.TriggerRunner).Triggers.Count == 0)
		{
			list.Add("There must be a Trigger specified for this instruction");
		}
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: DIYTrigger";
	}
}
