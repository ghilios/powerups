using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using NINA.Astrometry;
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

/// <summary>Trigger that interrupts the current sequence and substitutes a different instruction set.</summary>
[ExportMetadata("Name", "Interrupt Trigger")]
[ExportMetadata("Description", "This trigger will stop execution after the currently running instruction, allowing you to add whatever instructions you want before proceeding.")]
[ExportMetadata("Icon", "SequenceSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class InterruptTrigger : SequenceTrigger, IValidatable, IDSOTargetProxy
{
	private GeometryGroup HourglassIcon = (GeometryGroup)Application.Current.Resources["HourglassSVG"];

	public InputTarget Target;

	[JsonProperty]
	public IfContainer Runner { get; set; }

	public bool InFlight { get; set; }

	public IList<string> Issues => new List<string>();

	[ImportingConstructor]
	public InterruptTrigger()
	{
		Runner = new IfContainer();
		Runner.AttachNewParent(this.Parent);
		Runner.PseudoParent = (ISequenceEntity)this;
		IfContainer runner = Runner;
		WaitIndefinitely waitIndefinitely = new WaitIndefinitely();
		waitIndefinitely.Name = "Wait Indefinitely";
		waitIndefinitely.Icon = HourglassIcon;
		AddItem(runner, (ISequenceItem)waitIndefinitely);
	}

	private void AddItem(IfContainer runner, ISequenceItem item)
	{
		runner.Items.Add(item);
		((IDroppable)item).AttachNewParent((ISequenceContainer)runner);
	}

	private InterruptTrigger(InterruptTrigger copyMe)
	{
		this.CopyMetaData((SequenceTrigger)copyMe);
		this.Name = copyMe.Name;
		this.Icon = copyMe.Icon;
		Runner = copyMe.Runner.Clone();
		Runner.AttachNewParent(this.Parent);
		Runner.PseudoParent = (ISequenceEntity)this;
	}

	public override object Clone()
	{
		return new InterruptTrigger(this);
	}

	public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		InFlight = true;
		Target = DSOTarget.FindTarget(this.Parent);
		if (Target != null)
		{
			Logger.Info("Found Target: " + (object)Target);
			UpdateChildren((ISequenceContainer)Runner);
		}
		await Runner.Run(progress, token);
	}

	public override void AfterParentChanged()
	{
		foreach (ISequenceTrigger trigger in Runner.Triggers)
		{
			if (((IDroppable)trigger).Parent == null)
			{
				((IDroppable)trigger).AttachNewParent((ISequenceContainer)Runner);
			}
		}
		foreach (ISequenceItem item in Runner.Items)
		{
			if (((IDroppable)item).Parent == null)
			{
				((IDroppable)item).AttachNewParent((ISequenceContainer)Runner);
			}
		}
		Runner.AttachNewParent(this.Parent);
	}

	public InputTarget DSOProxyTarget()
	{
		return Target;
	}

	public InputTarget FindTarget(ISequenceContainer c)
	{
		while (c != null)
		{
			IDeepSkyObjectContainer val = (c as IDeepSkyObjectContainer);
			if (val != null)
			{
				return val.Target;
			}
			c = ((IDroppable)c).Parent;
		}
		return null;
	}

	private void UpdateChildren(ISequenceContainer c)
	{
		foreach (ISequenceItem item in c.Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
	}

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		return !InFlight;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: InterruptTrigger";
	}

	public bool Validate()
	{
		foreach (ISequenceItem item in Runner.Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)Runner);
		}
		Target = DSOTarget.FindTarget(this.Parent);
		if (Target != null)
		{
			UpdateChildren((ISequenceContainer)Runner);
		}
		Runner.Validate();
		return true;
	}
}
