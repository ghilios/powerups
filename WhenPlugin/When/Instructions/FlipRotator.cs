using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyRotator;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Mechanical rotator instruction that performs a 180 degree flip — useful in DIY meridian-flip flows.</summary>
[ExportMetadata("Name", "FlipRotator")]
[ExportMetadata("Description", "Lbl_SequenceItem_Rotator_MoveRotatorMechanical_Description")]
[ExportMetadata("Icon", "RotatorSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class FlipRotator : SequenceItem, IValidatable
{
	private IRotatorMediator rotatorMediator;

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

	public string MechanicalPosition { get; set; } = "Unknown";

	[ImportingConstructor]
	public FlipRotator(IRotatorMediator RotatorMediator)
	{
		rotatorMediator = RotatorMediator;
	}

	private FlipRotator(FlipRotator cloneMe)
		: this(cloneMe.rotatorMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		return new FlipRotator(this);
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		RotatorInfo info = ((IDeviceMediator<IRotatorVM, IRotatorConsumer, RotatorInfo>)(object)rotatorMediator).GetInfo();
		if (((DeviceInfo)info).Connected)
		{
			float mechanicalPosition = info.MechanicalPosition;
			mechanicalPosition = ((mechanicalPosition > 180f) ? (mechanicalPosition - 180f) : (mechanicalPosition + 180f));
			if (mechanicalPosition == 360f)
			{
				mechanicalPosition = 0f;
			}
			return rotatorMediator.MoveMechanical(mechanicalPosition, token);
		}
		throw new SequenceEntityFailedException();
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (!((DeviceInfo)((IDeviceMediator<IRotatorVM, IRotatorConsumer, RotatorInfo>)(object)rotatorMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblRotatorNotConnected"]);
			MechanicalPosition = "Unknown";
		}
		else
		{
			MechanicalPosition = ((IDeviceMediator<IRotatorVM, IRotatorConsumer, RotatorInfo>)(object)rotatorMediator).GetInfo().MechanicalPosition.ToString();
		}
		this.RaisePropertyChanged("MechanicalPosition");
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"FlipRotator"}, Mechanical Position: {MechanicalPosition}";
	}
}
