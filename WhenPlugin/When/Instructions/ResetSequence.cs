using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Resets all sequence/condition counters to their starting state.</summary>
[ExportMetadata("Name", "Reset Sequence")]
[ExportMetadata("Description", "Resets the running sequence")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[JsonObject(MemberSerialization.OptIn)]
public class ResetSequence : SequenceItem
{
	[ImportingConstructor]
	public ResetSequence()
	{
	}

	public ResetSequence(ResetSequence copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		for (ISequenceEntity parent = (ISequenceEntity)this.Parent; parent != null; parent = (ISequenceEntity)(object)((IDroppable)parent).Parent)
		{
			if (parent is SequenceRootContainer)
			{
				((ISequenceContainer)parent).ResetAll();
				break;
			}
		}
		return Task.CompletedTask;
	}

	public override object Clone()
	{
		return new ResetSequence(this);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: ResetSequence";
	}
}
