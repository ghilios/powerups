using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger that fires the moment the active target crosses the meridian.</summary>
[ExportMetadata("Name", "Wait to Pass Meridian")]
[ExportMetadata("Description", "Waits until the scope has passed the meridian by the amount specified as 'Minutes after Meridian' in the Meridian Flip Settings (in Options -> Imaging).")]
[ExportMetadata("Icon", "MeridianFlipSVG")]
[ExportMetadata("Category", "Powerups (Meridian Flip)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class PassMeridian : DIYMFOnly, IValidatable
{
	private ITelescopeMediator telescopeMediator;

	private IProfileService profileService;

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

	private bool Waiting { get; set; }

	public virtual double PauseTimeBeforeMeridian
	{
		get
		{
			return FindTrigger()?.PauseTimeBeforeMeridian ?? 0.0;
		}
		set
		{
		}
	}

	public virtual double MinutesAfterMeridian
	{
		get
		{
			return FindTrigger()?.MinutesAfterMeridian ?? 0.0;
		}
		set
		{
		}
	}

	public virtual double MaxMinutesAfterMeridian
	{
		get
		{
			return FindTrigger()?.MaxMinutesAfterMeridian ?? 0.0;
		}
		set
		{
		}
	}

	public virtual double TimeToMeridianFlip
	{
		get
		{
			DIYMeridianFlipTrigger dIYMeridianFlipTrigger = FindTrigger();
			if (dIYMeridianFlipTrigger != null)
			{
				return dIYMeridianFlipTrigger.TimeToMeridianFlip;
			}
			Logger.Error("Can't find DIYMF");
			return 0.0;
		}
		set
		{
		}
	}

	[ImportingConstructor]
	public PassMeridian(ITelescopeMediator telescopeMediator, IProfileService profileService)
	{
		this.telescopeMediator = telescopeMediator;
		this.profileService = profileService;
		this.Name = this.Name;
		this.Icon = this.Icon;
		Waiting = false;
		FlipStatus = "Waiting...";
	}

	public PassMeridian(PassMeridian copyMe)
		: this(copyMe.telescopeMediator, copyMe.profileService)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			this.Name = copyMe.Name;
			this.Icon = copyMe.Icon;
			Waiting = false;
			FlipStatus = copyMe.FlipStatus;
		}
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

	protected virtual TimeSpan CalculateMaximumTimeRemainaing()
	{
		return TimeSpan.FromHours(TimeToMeridianFlip);
	}

	protected virtual TimeSpan CalculateMinimumTimeRemaining()
	{
		double value = MaxMinutesAfterMeridian - MinutesAfterMeridian;
		TimeSpan timeSpan = CalculateMaximumTimeRemainaing() - TimeSpan.FromMinutes(value);
		if (timeSpan < TimeSpan.Zero)
		{
			timeSpan = TimeSpan.Zero;
		}
		return timeSpan;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Logger.Trace("Meridian Flip - Passing meridian");
		TimeSpan remainingTime = CalculateMinimumTimeRemaining();
		progress.Report(new ApplicationStatus
		{
			Status = Loc.Instance["LblStopTracking"]
		});
		Logger.Info("Meridian Flip - Stopping tracking to pass meridian; time remaining = " + remainingTime);
		Waiting = true;
		telescopeMediator.SetTrackingEnabled(false);
		do
		{
			progress.Report(new ApplicationStatus
			{
				Status = remainingTime.ToString("hh\\:mm\\:ss")
			});
			remainingTime -= await CoreUtil.Delay(1000, token);
			if (MinutesAfterMeridian > 0.0)
			{
				FlipStatus = $"Flip expected at {TimeString(remainingTime)}, {MinutesAfterMeridian} minutes after transit";
			}
			else
			{
				FlipStatus = "Flip expected at " + TimeString(remainingTime);
			}
			this.RaisePropertyChanged("FlipStatus");
		}
		while (remainingTime.TotalSeconds >= 1.0);
		progress.Report(new ApplicationStatus
		{
			Status = Loc.Instance["LblResumeTracking"]
		});
		Waiting = false;
		Logger.Info("Meridian Flip - Resuming tracking after passing meridian");
		telescopeMediator.SetTrackingEnabled(true);
	}

	public override object Clone()
	{
		return new PassMeridian(this);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: PassMeridian+";
	}

	private string TimeString(TimeSpan min)
	{
		return (DateTime.Now + min).ToString("T", CultureInfo.CurrentCulture);
	}

	public override bool Validate()
	{
		List<string> list = new List<string>();
		if (!IsInsideMeridianFlipEvent())
		{
			return false;
		}
		TelescopeInfo info = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo();
		if ((int)this.Status == 2)
		{
			FlipStatus = "Completed";
		}
		else if (!((DeviceInfo)info).Connected)
		{
			list.Add(Loc.Instance["LblTelescopeNotConnected"]);
			FlipStatus = "";
		}
		else
		{
			ContextCoordinates val = ItemUtility.RetrieveContextCoordinates(this.Parent);
			Coordinates coordinates;
			if (val != null)
			{
				coordinates = val.Coordinates;
				if (coordinates.RADegrees == 0.0 && coordinates.Dec == 0.0)
				{
					coordinates = info.Coordinates;
				}
			}
			else
			{
				coordinates = info.Coordinates;
			}
			if (!Waiting && coordinates != null)
			{
				TimeSpan timeSpan = MeridianFlip.TimeToMeridian(coordinates, Angle.ByHours(AstroUtil.GetLocalSiderealTimeNow(profileService.ActiveProfile.AstrometrySettings.Longitude)));
				TimeSpan timeSpan2 = TimeSpan.FromMinutes(Math.Max(MinutesAfterMeridian, MaxMinutesAfterMeridian));
				if (timeSpan2 == TimeSpan.Zero)
				{
					FlipStatus = "Expected at " + TimeString(timeSpan) + ".";
				}
				else if (MinutesAfterMeridian == MaxMinutesAfterMeridian)
				{
					FlipStatus = $"Expected at {TimeString(timeSpan + TimeSpan.FromMinutes(MinutesAfterMeridian))}, {timeSpan2.Minutes} minutes after transit.";
				}
				else
				{
					FlipStatus = $"Expected {TimeString(timeSpan + TimeSpan.FromMinutes(MinutesAfterMeridian))} - {TimeString(timeSpan + timeSpan2)}, up to {timeSpan2.Minutes} minutes after transit.";
				}
			}
		}
		this.RaisePropertyChanged("FlipStatus");
		Issues = list;
		return list.Count == 0;
	}
}
