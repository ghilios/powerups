using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyDome;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Imperative meridian-flip instruction — performs the full flip cycle once when reached.</summary>
[ExportMetadata("Name", "Flip Scope")]
[ExportMetadata("Description", "Performs the actual meridian flip. Stops tracking, flips the scope by slewing, and restarts tracking.")]
[ExportMetadata("Icon", "MeridianFlipSVG")]
[ExportMetadata("Category", "Powerups (Meridian Flip)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class DoFlip : DIYMFOnly, IValidatable
{
	private ITelescopeMediator telescopeMediator;

	private IDomeMediator domeMediator;

	private IDomeFollower domeFollower;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public override string FlipStatus { get; set; }

	public override IList<string> Issues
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
	public DoFlip(ITelescopeMediator telescopeMediator, IDomeMediator domeMediator, IDomeFollower domeFollower)
	{
		this.telescopeMediator = telescopeMediator;
		this.domeMediator = domeMediator;
		this.domeFollower = domeFollower;
		this.Name = this.Name;
		this.Icon = this.Icon;
	}

	public DoFlip(DoFlip copyMe)
		: this(copyMe.telescopeMediator, copyMe.domeMediator, copyMe.domeFollower)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			this.Name = copyMe.Name;
			this.Icon = copyMe.Icon;
			FlipStatus = copyMe.FlipStatus;
		}
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		progress.Report(new ApplicationStatus
		{
			Status = Loc.Instance["LblFlippingScope"]
		});
		Coordinates coordinates = ItemUtility.RetrieveContextCoordinates(this.Parent).Coordinates;
		Logger.Info($"Meridian Flip - Scope will flip to coordinates RA: {coordinates.RAString} Dec: {coordinates.DecString} Epoch: {coordinates.Epoch}");
		bool value = await telescopeMediator.MeridianFlip(coordinates, token);
		Logger.Trace($"Meridian Flip - Successful flip: {value}");
		DomeInfo info = ((IDeviceMediator<IDomeVM, IDomeConsumer, DomeInfo>)(object)domeMediator).GetInfo();
		if (((DeviceInfo)info).Connected && info.CanSetAzimuth && !domeFollower.IsFollowing)
		{
			progress.Report(new ApplicationStatus
			{
				Status = Loc.Instance["LblSynchronizingDome"]
			});
			Logger.Info("Meridian Flip - Synchronize dome to scope since dome following is not enabled");
			if (!(await domeFollower.TriggerTelescopeSync()))
			{
				Notification.ShowWarning(Loc.Instance["LblDomeSyncFailureDuringMeridianFlip"]);
				Logger.Warning("Meridian Flip - Synchronize dome operation didn't complete successfully. Moving on");
			}
		}
	}

	public override object Clone()
	{
		return new DoFlip(this);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: DoFlip+";
	}

	private DIYMeridianFlipTrigger FindTrigger()
	{
		for (ISequenceContainer parent = this.Parent; parent != null; parent = ((IDroppable)parent).Parent)
		{
			SequenceContainer val = (parent as SequenceContainer);
			if (val != null)
			{
				foreach (SequenceTrigger trigger in val.Triggers)
				{
					if (trigger is DIYMeridianFlipTrigger result)
					{
						return result;
					}
				}
			}
		}
		return null;
	}

	public override bool Validate()
	{
		List<string> list = new List<string>();
		if (!IsInsideMeridianFlipEvent())
		{
			return false;
		}
		if ((int)this.Status == 2)
		{
			FlipStatus = "Completed";
			this.RaisePropertyChanged("FlipStatus");
			return true;
		}
		if (!((DeviceInfo)((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblTelescopeNotConnected"]);
			FlipStatus = "Telescope not connected";
			this.RaisePropertyChanged("FlipStatus");
		}
		else
		{
			ContextCoordinates obj = ItemUtility.RetrieveContextCoordinates(this.Parent);
			Coordinates val = ((obj != null) ? obj.Coordinates : null);
			if (val != null)
			{
				if (val.RADegrees == 0.0 && val.Dec == 0.0)
				{
					val = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo().Coordinates;
				}
			}
			else
			{
				val = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo().Coordinates;
			}
			if (val != null)
			{
				FlipStatus = $"Scope will flip to coordinates RA: {val.RAString} Dec: {val.DecString} Epoch: {val.Epoch}";
			}
			else
			{
				FlipStatus = "Cannot retrieve scope coordinates";
			}
			this.RaisePropertyChanged("FlipStatus");
		}
		Issues = list;
		return list.Count == 0;
	}
}
