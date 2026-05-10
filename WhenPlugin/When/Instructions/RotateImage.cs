using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Rotates the rotator so that the next image's framing matches a target position angle (PA).</summary>
[ExportMetadata("Name", "Rotate Image")]
[ExportMetadata("Description", "Rotates the image in the Imaging pane by 180 degrees")]
[ExportMetadata("Icon", "MeridianFlipSVG")]
[ExportMetadata("Category", "Powerups (Meridian Flip)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class RotateImage : SequenceItem, IValidatable
{
	private IImagingMediator imagingMediator;

	private IList<string> issues = new List<string>();

	public IList<string> Issues
	{
		get
		{
			return issues;
		}
		set
		{
			issues = value;
			this.RaisePropertyChanged("Issues");
		}
	}

	[ImportingConstructor]
	public RotateImage(IImagingMediator imagingMediator)
	{
		this.imagingMediator = imagingMediator;
	}

	public RotateImage(RotateImage copyMe)
		: this(copyMe.imagingMediator)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		imagingMediator.SetImageRotation(imagingMediator.GetImageRotation() + 180);
		return Task.CompletedTask;
	}

	public override object Clone()
	{
		return new RotateImage(this);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: RotateImage";
	}

	public bool Validate()
	{
		List<string> list = (List<string>)(Issues = new List<string>());
		return list.Count == 0;
	}
}
