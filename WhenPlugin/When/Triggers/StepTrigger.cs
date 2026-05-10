using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger that fires once per loop pass (every iteration), useful for per-step bookkeeping.</summary>
[ExportMetadata("Name", "Single Step Trigger")]
[ExportMetadata("Description", "This trigger will stop before every instruction is executed.")]
[ExportMetadata("Icon", "SequenceSVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[JsonObject(MemberSerialization.OptIn)]
public class StepTrigger : SequenceTrigger, IValidatable
{
	private GeometryGroup HourglassIcon = (GeometryGroup)Application.Current.Resources["HourglassSVG"];

	private Random random = new Random();

	public bool InFlight { get; set; }

	public IList<string> Issues => new List<string>();

	[ImportingConstructor]
	public StepTrigger()
	{
		AddItem(this.TriggerRunner, (ISequenceItem)new Break());
	}

	private void AddItem(SequentialContainer runner, ISequenceItem item)
	{
		runner.Items.Add(item);
		((IDroppable)item).AttachNewParent((ISequenceContainer)runner);
	}

	private StepTrigger(StepTrigger copyMe)
	{
		this.CopyMetaData((SequenceTrigger)copyMe);
		this.Name = copyMe.Name;
		this.Icon = copyMe.Icon;
		this.TriggerRunner = (SequentialContainer)((SequenceItem)copyMe.TriggerRunner).Clone();
		if (((SequenceContainer)this.TriggerRunner).Items[0] is Break obj)
		{
			obj.Notify = false;
		}
	}

	public override object Clone()
	{
		return new StepTrigger(this);
	}

	public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		InFlight = true;
		try
		{
			await ((SequenceItem)this.TriggerRunner).Run(progress, token);
		}
		finally
		{
			InFlight = false;
			((SequenceContainer)this.TriggerRunner).ResetAll();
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
		foreach (ISequenceItem item in ((SequenceContainer)this.TriggerRunner).Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)this.TriggerRunner);
		}
		return true;
	}
}
