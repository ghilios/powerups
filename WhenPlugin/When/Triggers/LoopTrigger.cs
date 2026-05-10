using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Core.Utility;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger that fires its child instructions on every loop pass.</summary>
[ExportMetadata("Name", "Relaxed Loop")]
[ExportMetadata("Description", "This trigger will run the specified instructions when the underlying trigger is activated.")]
[ExportMetadata("Icon", "WandSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceCondition))]
[JsonObject(MemberSerialization.OptIn)]
public class LoopTrigger : SequenceCondition, IValidatable
{
	private static object lockObj = new object();

	private IList<string> issues = new List<string>();

	public override bool AllowMultiplePerSet => true;

	public ICommand DropIntoDIYTriggersCommand { get; set; }

	[JsonProperty]
	public SequentialContainer TriggerRunner { get; set; }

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
	public LoopTrigger()
	{
		DropIntoDIYTriggersCommand = new RelayCommand<DropIntoParameters>(DropInSequenceTrigger, false);
		TriggerRunner = new SequentialContainer();
	}

	public override object Clone()
	{
		LoopTrigger loopTrigger = new LoopTrigger();
		loopTrigger.Icon = this.Icon;
		loopTrigger.Name = this.Name;
		loopTrigger.Category = this.Category;
		loopTrigger.Description = this.Description;
		loopTrigger.TriggerRunner = (SequentialContainer)TriggerRunner.Clone();
		return loopTrigger;
	}

	private void DropInSequenceTrigger(DropIntoParameters parameters)
	{
		lock (lockObj)
		{
			IDroppable source = parameters.Source;
			ISequenceCondition val = (source as ISequenceCondition);
			ISequenceCondition val2 = (ISequenceCondition)((((IDroppable)val).Parent == null || parameters.Duplicate) ? ((object)(ISequenceCondition)((ICloneable)val).Clone()) : ((object)val));
			if ((object)((IDroppable)val2).Parent != TriggerRunner)
			{
				ISequenceContainer parent = ((IDroppable)val2).Parent;
				if (parent != null)
				{
					parent.Remove(val2);
				}
				((IDroppable)val2).AttachNewParent((ISequenceContainer)TriggerRunner);
			}
			TriggerRunner.Conditions.Clear();
			TriggerRunner.Conditions.Add(val2);
		}
	}

	public override void AfterParentChanged()
	{
		foreach (ISequenceCondition condition in TriggerRunner.Conditions)
		{
			if (((IDroppable)condition).Parent == null)
			{
				((IDroppable)condition).AttachNewParent((ISequenceContainer)TriggerRunner);
			}
		}
		TriggerRunner.AttachNewParent(this.Parent);
		if (TriggerRunner.Conditions.Count > 0)
		{
			((IDroppable)TriggerRunner.Conditions[0]).AfterParentChanged();
		}
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (TriggerRunner == null)
		{
			return true;
		}
		if (TriggerRunner.Conditions.Count == 0)
		{
			list.Add("Relaxed Loop must contain a Condition");
		}
		foreach (ISequenceCondition condition in TriggerRunner.Conditions)
		{
			IValidatable val = (condition as IValidatable);
			if (val != null)
			{
				val.Validate();
				list.AddRange(val.Issues);
			}
		}
		if (TriggerRunner.Conditions.Count > 0 && TriggerRunner.Conditions[0] is LoopCondition)
		{
			list.Add("Relaxed Loop cannot be used with Loop for Iterations");
		}
		Issues = list;
		return Issues.Count == 0;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: LoopTrigger";
	}

	public override bool Check(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (TriggerRunner.Conditions.Count == 0)
		{
			return false;
		}
		return TriggerRunner.Conditions[0].RunCheck(previousItem, nextItem);
	}
}
