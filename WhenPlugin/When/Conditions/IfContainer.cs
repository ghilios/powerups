using System;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using NINA.Astrometry;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Sequence container used as the body of a Powerups conditional/trigger; holds the instructions to run.</summary>
[ExportMetadata("Name", "")]
[ExportMetadata("Description", "Executes an instruction set if the predicate, based on the results of the previous instruction, is true")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class IfContainer : SequentialContainer, ISequenceContainer, ISequenceItem, ISequenceEntity, ICloneable, IDroppable, ISequenceHasChanged, IValidatable, IDeepSkyObjectContainer
{
	private object lockObj = new object();

	private ISequenceEntity iPseudoParent;

	public ISequenceEntity PseudoParent
	{
		get
		{
			return iPseudoParent;
		}
		set
		{
			iPseudoParent = value;
		}
	}

	public InputTarget Target
	{
		get
		{
			if (PseudoParent is IDSOTargetProxy iDSOTargetProxy && iDSOTargetProxy.DSOProxyTarget() != null)
			{
				return iDSOTargetProxy.DSOProxyTarget();
			}
			ISequenceEntity pseudoParent = PseudoParent;
			for (ISequenceContainer val = (pseudoParent as ISequenceContainer); val != null; val = ((IDroppable)val).Parent)
			{
				IDeepSkyObjectContainer val2 = (val as IDeepSkyObjectContainer);
				if (val2 != null)
				{
					return val2.Target;
				}
			}
			IProfileService profileService = WhenPlugin.ProfileService;
			InputTarget val3 = new InputTarget(Angle.ByDegree(profileService.ActiveProfile.AstrometrySettings.Latitude), Angle.ByDegree(profileService.ActiveProfile.AstrometrySettings.Longitude), profileService.ActiveProfile.AstrometrySettings.Horizon);
			ISequenceContainer val4 = this.Parent;
			if (val4 == null)
			{
				ISequenceEntity pseudoParent2 = PseudoParent;
				val4 = (pseudoParent2 as ISequenceContainer);
			}
			if (val4 != null)
			{
				ContextCoordinates val5 = ItemUtility.RetrieveContextCoordinates(val4);
				if (val5 != null)
				{
					val3.InputCoordinates.Coordinates = val5.Coordinates;
					val3.PositionAngle = val5.PositionAngle;
				}
			}
			return val3;
		}
		set
		{
		}
	}

	public NighttimeData NighttimeData
	{
		get
		{
			throw new NotImplementedException();
		}
	}

	public override IfContainer Clone()
	{
		IfContainer ifContainer = new IfContainer();
		ifContainer.Items = new ObservableCollection<ISequenceItem>(this.Items.Select(delegate(ISequenceItem i)
		{
			object obj = ((ICloneable)i).Clone();
			return (ISequenceItem)((obj is ISequenceItem) ? obj : null);
		}));
		foreach (ISequenceItem item in ifContainer.Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)ifContainer);
		}
		this.AttachNewParent(this.Parent);
		return ifContainer;
	}

	public override void ResetProgress()
	{
		this.ResetProgress();
		if (PseudoParent != null && PseudoParent is WhenSwitch whenSwitch)
		{
			whenSwitch.Disabled = false;
		}
	}

	public override void Initialize()
	{
		this.Initialize();
		foreach (ISequenceItem item in this.Items)
		{
			((ISequenceEntity)item).Initialize();
		}
	}

	public void MoveUp(ISequenceItem item)
	{
		lock (lockObj)
		{
			if (this.Items.IndexOf(item) != 0)
			{
				this.MoveUp(item);
			}
		}
	}
}
