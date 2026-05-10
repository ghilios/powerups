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

/// <summary>Generic do-it-yourself trigger that fires its child instructions on a user-defined condition.</summary>
[ExportMetadata("Name", "DIY Trigger")]
[ExportMetadata("Description", "This trigger will run the specified instructions when the underlying trigger is activated.")]
[ExportMetadata("Icon", "WandSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class DIYTrigger : SequenceTrigger, IValidatable
{
	private static object lockObj = new object();

	private IList<string> issues = new List<string>();

	public override bool AllowMultiplePerSet => true;

	public ICommand DropIntoDIYTriggersCommand { get; set; }

	public bool InFlight { get; set; }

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
	public DIYTrigger()
	{
		DropIntoDIYTriggersCommand = new RelayCommand<DropIntoParameters>(DropInSequenceTrigger, false);
	}

	public override object Clone()
	{
		DIYTrigger dIYTrigger = new DIYTrigger();
		dIYTrigger.Icon = this.Icon;
		dIYTrigger.Name = this.Name;
		dIYTrigger.Category = this.Category;
		dIYTrigger.Description = this.Description;
		dIYTrigger.TriggerRunner = (SequentialContainer)((SequenceItem)this.TriggerRunner).Clone();
		return dIYTrigger;
	}

	private void DropInSequenceTrigger(DropIntoParameters parameters)
	{
		lock (lockObj)
		{
			IDroppable source = parameters.Source;
			ISequenceTrigger val = (source as ISequenceTrigger);
			ISequenceTrigger val2 = (ISequenceTrigger)((((IDroppable)val).Parent == null || parameters.Duplicate) ? ((object)(ISequenceTrigger)((ICloneable)val).Clone()) : ((object)val));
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
			Logger.Info("DIY Trigger executing...");
			await ((SequenceItem)this.TriggerRunner).Run(progress, token);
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

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (InFlight)
		{
			return false;
		}
		if (((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() == null)
		{
			return false;
		}
		ISequenceTrigger val = ((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault();
		bool num = val.ShouldTrigger(previousItem, nextItem);
		if (num)
		{
			Logger.Info("DIY Trigger " + ((ISequenceEntity)val).Name + " ShouldTrigger returning true");
		}
		return num;
	}

	public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (InFlight)
		{
			return false;
		}
		if (((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() == null)
		{
			return false;
		}
		ISequenceTrigger val = ((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault();
		bool num = val.ShouldTriggerAfter(previousItem, nextItem);
		if (num)
		{
			Logger.Info("DIY Trigger " + ((ISequenceEntity)val).Name + " ShouldTriggerAfter returning true");
		}
		return num;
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
		if (((SequenceContainer)this.TriggerRunner).Triggers.Count > 0)
		{
			((IDroppable)((SequenceContainer)this.TriggerRunner).Triggers[0]).AfterParentChanged();
		}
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
		return true;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: DIYTrigger";
	}
}
