using System.Collections.Generic;
using NINA.Core.Utility;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;

namespace WhenPlugin.When;

/// <summary>Performs only the meridian-flip rotator move, without the slew/center cycle.</summary>
public abstract class DIYMFOnly : SequenceItem, IValidatable
{
	public abstract IList<string> Issues { get; set; }

	public abstract string FlipStatus { get; set; }

	public override void AfterParentChanged()
	{
		Validate();
	}

	public abstract bool Validate();

	protected bool IsInsideMeridianFlipEvent()
	{
		ISequenceContainer parent = this.Parent;
		for (SequenceContainer val = (parent as SequenceContainer); val != null; val = (SequenceContainer)val.Parent)
		{
			foreach (SequenceTrigger trigger in val.Triggers)
			{
				if (trigger is DIYMeridianFlipTrigger)
				{
					return true;
				}
			}
		}
		List<string> list = new List<string>();
		list.Add("This instruction MUST be inside a DIY Meridian Flip trigger");
		FlipStatus = "This instruction must be within a DIY Meridian Flip trigger";
		this.RaisePropertyChanged("FlipStatus");
		Issues = list;
		return false;
	}
}
