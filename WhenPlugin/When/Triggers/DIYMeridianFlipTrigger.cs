using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Core.Utility.WindowService;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.PlateSolving.Interfaces;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Autofocus;
using NINA.Sequencer.SequenceItem.Guider;
using NINA.Sequencer.SequenceItem.Platesolving;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>User-customizable meridian-flip trigger with full control of the pre/post-flip instruction sets.</summary>
[ExportMetadata("Name", "DIY Meridian Flip Trigger")]
[ExportMetadata("Description", "Trigger for DYI Meridian Flip")]
[ExportMetadata("Icon", "MeridianFlipSVG")]
[ExportMetadata("Category", "Powerups (Meridian Flip)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class DIYMeridianFlipTrigger : SequenceTrigger, IMeridianFlipTrigger, ISequenceTrigger, ISequenceEntity, ICloneable, IDroppable, ISequenceHasChanged, IValidatable, IDSOTargetProxy
{
	protected IProfileService profileService;

	protected ITelescopeMediator telescopeMediator;

	protected IApplicationStatusMediator applicationStatusMediator;

	protected ICameraMediator cameraMediator;

	protected IFocuserMediator focuserMediator;

	protected IMeridianFlipVMFactory meridianFlipVMFactory;

	protected IGuiderMediator guiderMediator;

	protected IImageHistoryVM history;

	protected IFilterWheelMediator filterWheelMediator;

	protected IAutoFocusVMFactory autoFocusVMFactory;

	protected IDomeMediator domeMediator;

	protected IDomeFollower domeFollower;

	protected IPlateSolverFactory plateSolverFactory;

	protected IWindowServiceFactory windowServiceFactory;

	protected IImagingMediator imagingMediator;

	private GeometryGroup GuiderIcon = (GeometryGroup)Application.Current.Resources["GuiderSVG"];

	private GeometryGroup MeridianFlipIcon = (GeometryGroup)Application.Current.Resources["MeridianFlipSVG"];

	private GeometryGroup CameraIcon = (GeometryGroup)Application.Current.Resources["CameraSVG"];

	private GeometryGroup PlatesolveIcon = (GeometryGroup)Application.Current.Resources["PlatesolveSVG"];

	private GeometryGroup HourglassIcon = (GeometryGroup)Application.Current.Resources["HourglassSVG"];

	protected DateTime lastFlipTime = DateTime.MinValue;

	protected Coordinates lastFlipCoordiantes;

	public static DIYMeridianFlipTrigger INSTANCE;

	public static bool SequenceRunning;

	protected IList<string> issues = new List<string>();

	protected DateTime latestFlipTime;

	protected DateTime earliestFlipTime;

	private double minutesAfterMeridian;

	private double pauseTimeBeforeMeridian;

	private double maxMinutesAfterMeridian;

	private MeridianFlipSettings MFSettings = new MeridianFlipSettings();

	[JsonProperty]
	public string FlipStatus { get; set; }

	public bool InFlight { get; set; }

	public IList<string> Issues
	{
		get
		{
			return issues;
		}
		set
		{
			issues = ImmutableList.CreateRange(value);
			this.RaisePropertyChanged("Issues");
		}
	}

	public ISequenceContainer TriggerContext { get; set; }

	[JsonProperty]
	public virtual double MinutesAfterMeridian
	{
		get
		{
			return minutesAfterMeridian;
		}
		set
		{
			minutesAfterMeridian = value;
			this.RaisePropertyChanged("MinutesAfterMeridian");
		}
	}

	[JsonProperty]
	public virtual double PauseTimeBeforeMeridian
	{
		get
		{
			return pauseTimeBeforeMeridian;
		}
		set
		{
			pauseTimeBeforeMeridian = value;
			this.RaisePropertyChanged("PauseTimeBeforeMeridian");
		}
	}

	[JsonProperty]
	public virtual double MaxMinutesAfterMeridian
	{
		get
		{
			return maxMinutesAfterMeridian;
		}
		set
		{
			maxMinutesAfterMeridian = value;
			this.RaisePropertyChanged("MaxMinutesAfterMeridian");
		}
	}

	public virtual bool UseSideOfPier
	{
		get
		{
			return profileService.ActiveProfile.MeridianFlipSettings.UseSideOfPier;
		}
		set
		{
		}
	}

	public virtual DateTime LatestFlipTime
	{
		get
		{
			return latestFlipTime;
		}
		protected set
		{
			latestFlipTime = value;
			this.RaisePropertyChanged("LatestFlipTime");
		}
	}

	public virtual DateTime EarliestFlipTime
	{
		get
		{
			return earliestFlipTime;
		}
		protected set
		{
			earliestFlipTime = value;
			this.RaisePropertyChanged("EarliestFlipTime");
		}
	}

	public virtual double TimeToMeridianFlip
	{
		get
		{
			TelescopeInfo info = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo();
			try
			{
				if (info.TrackingEnabled)
				{
					MFSettings.MinutesAfterMeridian = MinutesAfterMeridian;
					MFSettings.MaxMinutesAfterMeridian = MaxMinutesAfterMeridian;
					MFSettings.PauseTimeBeforeMeridian = PauseTimeBeforeMeridian;
					return MeridianFlip.TimeToMeridianFlip((IMeridianFlipSettings)MFSettings, info.Coordinates, Angle.ByHours(info.SiderealTime), info.SideOfPier).TotalHours;
				}
			}
			catch (Exception ex)
			{
				Logger.Error(ex);
				Notification.ShowExternalError(ex.Message, Loc.Instance["LblASCOMDriverError"]);
			}
			return 24.0;
		}
		set
		{
		}
	}

	public InputTarget Target { get; set; }

	[ImportingConstructor]
	public DIYMeridianFlipTrigger(IProfileService profileService, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator, IFocuserMediator focuserMediator, IApplicationStatusMediator applicationStatusMediator, IMeridianFlipVMFactory meridianFlipVMFactory, IGuiderMediator guiderMediator, IImageHistoryVM history, IFilterWheelMediator filterWheelMediator, IAutoFocusVMFactory autoFocusVMFactory, IDomeMediator domeMediator, IDomeFollower domeFollower, IPlateSolverFactory plateSolverFactory, IWindowServiceFactory windowServiceFactory, IImagingMediator imagingMediator)
	{
		this.profileService = profileService;
		this.telescopeMediator = telescopeMediator;
		this.applicationStatusMediator = applicationStatusMediator;
		this.cameraMediator = cameraMediator;
		this.focuserMediator = focuserMediator;
		this.meridianFlipVMFactory = meridianFlipVMFactory;
		this.guiderMediator = guiderMediator;
		this.history = history;
		this.filterWheelMediator = filterWheelMediator;
		this.autoFocusVMFactory = autoFocusVMFactory;
		this.domeMediator = domeMediator;
		this.domeFollower = domeFollower;
		this.plateSolverFactory = plateSolverFactory;
		this.windowServiceFactory = windowServiceFactory;
		this.imagingMediator = imagingMediator;
		this.Name = this.Name;
		this.Icon = this.Icon;
		FlipStatus = "Waiting for a NINA sequence to start...";
		this.TriggerRunner = (SequentialContainer)new IfContainer();
		AddItem(this.TriggerRunner, (ISequenceItem)new StopGuiding(guiderMediator)
		{
			Name = "Stop Guiding",
			Icon = GuiderIcon
		});
		SequentialContainer triggerRunner = this.TriggerRunner;
		PassMeridian passMeridian = new PassMeridian(telescopeMediator, profileService);
		passMeridian.Name = "Wait to Pass Meridian";
		passMeridian.Icon = MeridianFlipIcon;
		AddItem(triggerRunner, (ISequenceItem)passMeridian);
		SequentialContainer triggerRunner2 = this.TriggerRunner;
		DoFlip doFlip = new DoFlip(telescopeMediator, domeMediator, domeFollower);
		doFlip.Name = "Flip Scope";
		doFlip.Icon = MeridianFlipIcon;
		AddItem(triggerRunner2, (ISequenceItem)doFlip);
		SequentialContainer triggerRunner3 = this.TriggerRunner;
		WaitForTimeSpan waitForTimeSpan = new WaitForTimeSpan();
		waitForTimeSpan.Name = "Settle (Wait for Time Span)";
		waitForTimeSpan.Icon = HourglassIcon;
		waitForTimeSpan.Time = 10;
		AddItem(triggerRunner3, (ISequenceItem)waitForTimeSpan);
		AddItem(this.TriggerRunner, (ISequenceItem)new RunAutofocus(profileService, history, cameraMediator, filterWheelMediator, focuserMediator, autoFocusVMFactory)
		{
			Name = "Run Autofocus",
			Icon = CameraIcon
		});
		Center item = new Center(profileService, telescopeMediator, imagingMediator, filterWheelMediator, guiderMediator, domeMediator, domeFollower, plateSolverFactory, windowServiceFactory)
		{
			Name = "Slew and center",
			Icon = PlatesolveIcon
		};
		AddItem(this.TriggerRunner, (ISequenceItem)item);
		AddItem(this.TriggerRunner, (ISequenceItem)new StartGuiding(guiderMediator)
		{
			Name = "Start Guiding",
			Icon = GuiderIcon
		});
		SequentialContainer triggerRunner4 = this.TriggerRunner;
		WaitForTimeSpan waitForTimeSpan2 = new WaitForTimeSpan();
		waitForTimeSpan2.Name = "Settle (Wait for Time Span)";
		waitForTimeSpan2.Icon = HourglassIcon;
		waitForTimeSpan2.Time = 5;
		AddItem(triggerRunner4, (ISequenceItem)waitForTimeSpan2);
		PauseTimeBeforeMeridian = profileService.ActiveProfile.MeridianFlipSettings.PauseTimeBeforeMeridian;
		MaxMinutesAfterMeridian = profileService.ActiveProfile.MeridianFlipSettings.MaxMinutesAfterMeridian;
		MinutesAfterMeridian = profileService.ActiveProfile.MeridianFlipSettings.MinutesAfterMeridian;
	}

	private void AddItem(SequentialContainer runner, ISequenceItem item)
	{
		runner.Items.Add(item);
		((IDroppable)item).AttachNewParent((ISequenceContainer)runner);
	}

	private DIYMeridianFlipTrigger(DIYMeridianFlipTrigger copyMe)
		: this(copyMe.profileService, copyMe.cameraMediator, copyMe.telescopeMediator, copyMe.focuserMediator, copyMe.applicationStatusMediator, copyMe.meridianFlipVMFactory, copyMe.guiderMediator, copyMe.history, copyMe.filterWheelMediator, copyMe.autoFocusVMFactory, copyMe.domeMediator, copyMe.domeFollower, copyMe.plateSolverFactory, copyMe.windowServiceFactory, copyMe.imagingMediator)
	{
		this.CopyMetaData((SequenceTrigger)copyMe);
		this.Name = copyMe.Name;
		this.Icon = copyMe.Icon;
		FlipStatus = copyMe.FlipStatus;
		this.TriggerRunner = (SequentialContainer)(object)(IfContainer)((SequenceItem)copyMe.TriggerRunner).Clone();
		((SequenceItem)this.TriggerRunner).AttachNewParent(this.Parent);
		((IfContainer)this.TriggerRunner).PseudoParent = (ISequenceEntity)this;
		PauseTimeBeforeMeridian = copyMe.PauseTimeBeforeMeridian;
		MaxMinutesAfterMeridian = copyMe.MaxMinutesAfterMeridian;
		MinutesAfterMeridian = copyMe.MinutesAfterMeridian;
	}

	public override object Clone()
	{
		return new DIYMeridianFlipTrigger(this);
	}

	public override void AfterParentChanged()
	{
		lastFlipTime = DateTime.MinValue;
		lastFlipCoordiantes = null;
		foreach (ISequenceItem item in ((SequenceContainer)this.TriggerRunner).Items)
		{
			if (((IDroppable)item).Parent == null)
			{
				((IDroppable)item).AttachNewParent((ISequenceContainer)this.TriggerRunner);
			}
		}
		((SequenceItem)this.TriggerRunner).AttachNewParent(this.Parent);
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

	protected virtual TimeSpan CalculateMaximumTimeRemainaing()
	{
		return TimeSpan.FromHours(TimeToMeridianFlip);
	}

	protected virtual TimeSpan CalculateTransitTime()
	{
		return TimeSpan.FromHours(TimeToMeridianFlip) - TimeSpan.FromMinutes(MaxMinutesAfterMeridian);
	}

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (InFlight)
		{
			return false;
		}
		TelescopeInfo info = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo();
		_ = profileService.ActiveProfile.MeridianFlipSettings;
		if (!((DeviceInfo)info).Connected || double.IsNaN(info.TimeToMeridianFlip))
		{
			EarliestFlipTime = DateTime.MinValue;
			LatestFlipTime = DateTime.MinValue;
			FlipStatus = "Telescope is not connected.";
			this.RaisePropertyChanged("FlipStatus");
			Logger.Error(FlipStatus);
			return false;
		}
		if (!info.TrackingEnabled)
		{
			EarliestFlipTime = DateTime.MinValue;
			LatestFlipTime = DateTime.MinValue;
			FlipStatus = "Telescope is not tracking.";
			this.RaisePropertyChanged("FlipStatus");
			Logger.Info("Telescope is not tracking. Skip flip evaluation");
			return false;
		}
		CheckTarget();
		if (!UseSideOfPier && DateTime.Now - lastFlipTime < TimeSpan.FromHours(11.0) && lastFlipCoordiantes != null && (lastFlipCoordiantes - info.Coordinates).Distance.ArcMinutes < 20.0)
		{
			FlipStatus = "Flip for the current target already happened at " + TimeString(lastFlipTime) + ".";
			this.RaisePropertyChanged("FlipStatus");
			Logger.Info(FlipStatus);
			return false;
		}
		double value = ((nextItem != null) ? nextItem.GetEstimatedDuration().TotalSeconds : 0.0);
		TimeSpan timeSpan = CalculateMinimumTimeRemaining();
		TimeSpan timeSpan2 = CalculateMaximumTimeRemainaing();
		TimeSpan maximumTimeRemaining = timeSpan2;
		if (PauseTimeBeforeMeridian != 0.0)
		{
			timeSpan = timeSpan - TimeSpan.FromMinutes(MinutesAfterMeridian) - TimeSpan.FromMinutes(PauseTimeBeforeMeridian);
			timeSpan2 = timeSpan;
		}
		UpdateMeridianFlipTimeTriggerValues(timeSpan, maximumTimeRemaining, TimeSpan.FromMinutes(PauseTimeBeforeMeridian), TimeSpan.FromMinutes(MaxMinutesAfterMeridian));
		if (timeSpan <= TimeSpan.Zero && timeSpan2 > TimeSpan.Zero)
		{
			FlipStatus = "Flip due now through " + TimeString(timeSpan2) + ".";
			this.RaisePropertyChanged("FlipStatus");
			Logger.Info($"Meridian Flip - Remaining Time is between minimum and maximum flip time. Minimum time remaining {timeSpan}, maximum time remaining {timeSpan2}. Flip should happen now");
			return true;
		}
		if (UseSideOfPier && (int)info.SideOfPier == -1)
		{
			FlipStatus = "Side of pier is unknown; ignoring when calculating the flip time";
			this.RaisePropertyChanged("FlipStatus");
			Logger.Error("Side of Pier usage is enabled, however the side of pier reported by the driver is unknown. Ignoring side of pier to calculate the flip time");
		}
		if (UseSideOfPier && (int)info.SideOfPier != -1)
		{
			if (timeSpan2 <= TimeSpan.FromSeconds(value))
			{
				Angle val = Angle.ByHours(AstroUtil.EuclidianModulus(info.SiderealTime + maximumTimeRemaining.TotalHours, 24.0));
				PierSide val2 = MeridianFlip.ExpectedPierSide(info.Coordinates, val);
				if (info.SideOfPier == val2)
				{
					Logger.Info($"Meridian Flip - Telescope already reports expected pier side {info.SideOfPier}. Automated Flip is not necessary.");
					return false;
				}
				if (nextItem != null)
				{
					Logger.Info($"Meridian Flip - No more remaining time available before flip. Max remaining time {timeSpan2}, next instruction time {value}, next instruction {nextItem}. Flip should happen now");
				}
				else
				{
					Logger.Info($"Meridian Flip - No more remaining time available before flip. Max remaining time {timeSpan2}. Flip should happen now");
				}
				Logger.Info("TTMF: " + TimeToMeridianFlip + ", Dec: " + info.DeclinationString + ", RA: " + info.RightAscensionString);
				Logger.Info("MTR: " + timeSpan2.ToString() + ", NIT: " + TimeSpan.FromSeconds(value));
				Logger.Info("Pause: " + PauseTimeBeforeMeridian);
				FlipStatus = "Flip sequence start due now through " + TimeString(timeSpan2) + "!";
				this.RaisePropertyChanged("FlipStatus");
				Logger.Info(FlipStatus);
				return true;
			}
			PierSide val3 = MeridianFlip.ExpectedPierSide(info.Coordinates, Angle.ByHours(info.SiderealTime));
			if (info.SideOfPier == val3)
			{
				timeSpan2.ToString("hh\\:mm");
				string value2 = (((int)info.SideOfPier == 0) ? "East" : (((int)info.SideOfPier == 1) ? "West" : "unknown"));
				if (timeSpan == timeSpan2)
				{
					FlipStatus = $"Flip sequence start expected around {TimeString(timeSpan)}; transit at {TimeString(CalculateTransitTime())}; telescope side is {value2}.";
				}
				else
				{
					FlipStatus = $"Flip sequence start expected between {TimeString(timeSpan)} and {TimeString(timeSpan2)}; transit at {TimeString(CalculateTransitTime())}; telescope side is {value2}.";
				}
				this.RaisePropertyChanged("FlipStatus");
				Logger.Info($"Meridian Flip - There is still time remaining - max remaining time {timeSpan2}, next instruction time {value}, next instruction {nextItem} - and the telescope reports expected pier side {info.SideOfPier}. Automated Flip is not necessary.");
				return false;
			}
			bool flag = timeSpan2 <= TimeSpan.FromHours(12.0) && timeSpan2 >= TimeSpan.FromHours(11.0) - TimeSpan.FromMinutes(MaxMinutesAfterMeridian) - TimeSpan.FromMinutes(PauseTimeBeforeMeridian);
			if (flag)
			{
				FlipStatus = $"Flip didn't happen, as Side Of Pier is {info.SideOfPier} but expected to be {val3}. Flip should happen now";
				this.RaisePropertyChanged("FlipStatus");
				Logger.Info("TTMF: " + TimeToMeridianFlip + ", Dec: " + info.DeclinationString + ", RA: " + info.RightAscensionString);
				Logger.Info("MTR: " + timeSpan2.ToString() + ", NIT: " + TimeSpan.FromSeconds(value));
				Logger.Info("Pause: " + PauseTimeBeforeMeridian);
				Logger.Info($"Meridian Flip - Flip seems to not happened in time as Side Of Pier is {info.SideOfPier} but expected to be {val3}. Flip should happen now");
			}
			return flag;
		}
		if (timeSpan2 <= TimeSpan.FromSeconds(value) + TimeSpan.FromMinutes(2.0))
		{
			if (nextItem != null)
			{
				FlipStatus = $"Latest sequence start time is  {TimeString(timeSpan2)}, {nextItem} due at {value}. Flip should happen now";
				this.RaisePropertyChanged("FlipStatus");
				Logger.Info(FlipStatus);
			}
			else
			{
				FlipStatus = "Latest sequence start time is " + TimeString(timeSpan2) + ". Flip should happen now!";
				this.RaisePropertyChanged("FlipStatus");
				Logger.Info(FlipStatus);
			}
			return true;
		}
		if (timeSpan == timeSpan2)
		{
			FlipStatus = $"Flip sequence start expected around {TimeString(timeSpan)}; transit at {TimeString(CalculateTransitTime())}; telescope side unknown.";
		}
		else
		{
			FlipStatus = $"Flip sequence start expected between {TimeString(timeSpan)} and {TimeString(timeSpan2)}; transit at {TimeString(CalculateTransitTime())}; telescope side unknown.";
		}
		this.RaisePropertyChanged("FlipStatus");
		Logger.Info($"Meridian Flip - (Side of Pier usage is disabled) There is still time remaining. Max remaining time {timeSpan2}, next instruction time {value}, next instruction {nextItem}");
		return false;
	}

	private void CheckTarget()
	{
		InputTarget val = DSOTarget.FindTarget(this.Parent);
		if (val != null)
		{
			Target = val;
			SPLogger.Debug("Found Target: " + (object)Target);
			this.RaisePropertyChanged("Target");
			UpdateChildren((ISequenceContainer)this.TriggerRunner);
		}
		else
		{
			SPLogger.Debug("Running target not found");
		}
	}

	private string TimeString(DateTime min)
	{
		return min.ToString("T", CultureInfo.CurrentCulture);
	}

	private string TimeString(TimeSpan min)
	{
		return (DateTime.Now + min).ToString("T", CultureInfo.CurrentCulture);
	}

	protected virtual void UpdateMeridianFlipTimeTriggerValues(TimeSpan minimumTimeRemaining, TimeSpan maximumTimeRemaining, TimeSpan pauseBeforeMeridian, TimeSpan maximumTimeAfterMeridian)
	{
		if (pauseBeforeMeridian == TimeSpan.Zero)
		{
			EarliestFlipTime = DateTime.Now + minimumTimeRemaining;
			LatestFlipTime = DateTime.Now + maximumTimeRemaining;
		}
		else
		{
			EarliestFlipTime = DateTime.Now + maximumTimeRemaining - maximumTimeAfterMeridian - pauseBeforeMeridian;
			LatestFlipTime = DateTime.Now + maximumTimeRemaining - maximumTimeAfterMeridian - pauseBeforeMeridian;
		}
	}

	public override string ToString()
	{
		return "Trigger: DIY Meridian Flip Trigger+";
	}

	public override bool ShouldTriggerAfter(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		return false;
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
		}
	}

	public virtual bool Validate()
	{
		if (this.TriggerRunner == null)
		{
			return true;
		}
		if (!(this.TriggerRunner is IfContainer))
		{
			IfContainer ifContainer = new IfContainer();
			foreach (ISequenceItem item in ((SequenceContainer)this.TriggerRunner).Items)
			{
				ISequenceItem val = (ISequenceItem)((ICloneable)item).Clone();
				ifContainer.Items.Add(val);
				((IDroppable)val).AttachNewParent((ISequenceContainer)ifContainer);
			}
			ifContainer.AttachNewParent(this.Parent);
			this.TriggerRunner = (SequentialContainer)ifContainer;
		}
		((IfContainer)this.TriggerRunner).PseudoParent = (ISequenceEntity)this;
		bool flag = true;
		foreach (ISequenceItem item2 in ((SequenceContainer)this.TriggerRunner).Items)
		{
			IValidatable val2 = (item2 as IValidatable);
			if (val2 != null)
			{
				flag &= val2.Validate();
			}
		}
		CheckTarget();
		Issues.Clear();
		if (!flag)
		{
			Issues.Add("Expand the trigger to see the problematic instructions.");
		}
		this.RaisePropertyChanged("Issues");
		return flag;
	}

	private void UpdateChildren(ISequenceContainer c)
	{
		foreach (ISequenceItem item in c.Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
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
}
