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
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger that fires when the safety monitor transitions to Safe.</summary>
[ExportMetadata("Name", "Safe Trigger")]
[ExportMetadata("Description", "The specified trigger will run ONLY if the safety monitor reports 'Safe' conditions.")]
[ExportMetadata("Icon", "ShieldSVG")]
[ExportMetadata("Category", "Powerups (Safety)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class SafeTrigger : SequenceTrigger, IValidatable
{
	private ISafetyMonitorMediator safetyMediator;

	private static object lockObj = new object();

	private IList<string> issues = new List<string>();

	public override bool AllowMultiplePerSet => true;

	public ICommand SafeTriggerCommand { get; set; }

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
	public SafeTrigger(ISafetyMonitorMediator safetyMediator)
	{
		this.safetyMediator = safetyMediator;
		SafeTriggerCommand = new RelayCommand<DropIntoParameters>(DropInSequenceTrigger, false);
	}

	public override object Clone()
	{
		SafeTrigger safeTrigger = new SafeTrigger(safetyMediator);
		safeTrigger.Icon = this.Icon;
		safeTrigger.Name = this.Name;
		safeTrigger.Category = this.Category;
		safeTrigger.Description = this.Description;
		safeTrigger.TriggerRunner = (SequentialContainer)((SequenceItem)this.TriggerRunner).Clone();
		return safeTrigger;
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
			SequenceTrigger val = (SequenceTrigger)((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault();
			if (val != null)
			{
				await val.Execute(context, progress, token);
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

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (InFlight)
		{
			return false;
		}
		if (!((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)safetyMediator).GetInfo().IsSafe)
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
		if (InFlight)
		{
			return false;
		}
		if (!((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)safetyMediator).GetInfo().IsSafe)
		{
			return false;
		}
		if (((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() == null)
		{
			return false;
		}
		return ((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault().ShouldTriggerAfter(previousItem, nextItem);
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
	}

	public virtual bool Validate()
	{
		IList<string> list = new List<string>();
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
		if (((SequenceContainer)this.TriggerRunner).Triggers.FirstOrDefault() == null)
		{
			list.Add("No trigger has been specified");
		}
		if (!((DeviceInfo)((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)safetyMediator).GetInfo()).Connected)
		{
			list.Add("Safety monitor not connected");
		}
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: SafeTrigger";
	}
}
