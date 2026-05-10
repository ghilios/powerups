using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Raises a controlled failure (sets the current item to FAILED) so error-handling triggers can react.</summary>
[ExportMetadata("Name", "Fail (for testing)")]
[ExportMetadata("Description", "This instruction always fails; for experimenting with 'If Fails'!")]
[ExportMetadata("Icon", "HourglassSVG")]
[JsonObject(MemberSerialization.OptIn)]
public class Fail : SequenceItem
{
	[ImportingConstructor]
	public Fail()
	{
	}

	private Fail(Fail cloneMe)
		: base((SequenceItem)cloneMe)
	{
	}

	public override object Clone()
	{
		return new Fail(this);
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		await CoreUtil.Wait(TimeSpan.FromSeconds(0.5), true, token, progress, "");
		throw new SequenceEntityFailedException("Fail exception did its thing!");
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return TimeSpan.FromSeconds(5.0);
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"WaitIndefinitely"}, Time: 12 hours";
	}
}
