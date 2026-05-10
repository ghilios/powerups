using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NINA.Astrometry;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Core.Utility.WindowService;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyDome;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Equipment.Model;
using NINA.PlateSolving;
using NINA.PlateSolving.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Center-on-target instruction whose RA/Dec inputs are expressions, recomputed each pass.</summary>
[ExportMetadata("Name", "Slew to RA/Dec and Center +")]
[ExportMetadata("Description", "Slew to the decimal RA and Dec coordinates and center on them")]
[ExportMetadata("Icon", "PlatesolveSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class Center : SequenceItem, IValidatable
{
	protected IProfileService profileService;

	protected ITelescopeMediator telescopeMediator;

	protected IImagingMediator imagingMediator;

	protected IFilterWheelMediator filterWheelMediator;

	protected IGuiderMediator guiderMediator;

	protected IDomeMediator domeMediator;

	protected IDomeFollower domeFollower;

	protected IPlateSolverFactory plateSolverFactory;

	protected IWindowServiceFactory windowServiceFactory;

	private Expr _RAExpr;

	private Expr _DecExpr;

	private IList<string> issues = new List<string>();

	public PlateSolvingStatusVM PlateSolveStatusVM { get; } = new PlateSolvingStatusVM();

	[JsonProperty]
	public Expr RAExpr
	{
		get
		{
			return _RAExpr;
		}
		set
		{
			_RAExpr = value;
			this.RaisePropertyChanged("RAExpr");
		}
	}

	[JsonProperty]
	public Expr DecExpr
	{
		get
		{
			return _DecExpr;
		}
		set
		{
			_DecExpr = value;
			this.RaisePropertyChanged("DecExpr");
		}
	}

	[JsonProperty]
	public InputCoordinates Coordinates { get; set; }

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
	public Center(IProfileService profileService, ITelescopeMediator telescopeMediator, IImagingMediator imagingMediator, IFilterWheelMediator filterWheelMediator, IGuiderMediator guiderMediator, IDomeMediator domeMediator, IDomeFollower domeFollower, IPlateSolverFactory plateSolverFactory, IWindowServiceFactory windowServiceFactory)
	{
		this.profileService = profileService;
		this.telescopeMediator = telescopeMediator;
		this.imagingMediator = imagingMediator;
		this.filterWheelMediator = filterWheelMediator;
		this.guiderMediator = guiderMediator;
		this.domeMediator = domeMediator;
		this.domeFollower = domeFollower;
		this.plateSolverFactory = plateSolverFactory;
		this.windowServiceFactory = windowServiceFactory;
		Coordinates = new InputCoordinates();
		RAExpr = new Expr((ISequenceEntity)this);
		DecExpr = new Expr((ISequenceEntity)this);
	}

	private Center(Center cloneMe)
		: this(cloneMe.profileService, cloneMe.telescopeMediator, cloneMe.imagingMediator, cloneMe.filterWheelMediator, cloneMe.guiderMediator, cloneMe.domeMediator, cloneMe.domeFollower, cloneMe.plateSolverFactory, cloneMe.windowServiceFactory)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		Center center = new Center(this);
		InputCoordinates coordinates = Coordinates;
		center.Coordinates = ((coordinates != null) ? coordinates.Clone() : null);
		center.RAExpr = new Expr((ISequenceEntity)center, RAExpr.Expression);
		center.RAExpr.Setter = RASetter;
		center.DecExpr = new Expr((ISequenceEntity)center, DecExpr.Expression);
		center.DecExpr.Setter = DecSetter;
		return center;
	}

	public void RASetter(Expr expr)
	{
		expr.Error = null;
		if (expr.Value < 0.0 || expr.Value > 24.0)
		{
			expr.Error = "RA must be between 0 and 24 hours";
		}
	}

	public void DecSetter(Expr expr)
	{
		expr.Error = null;
		if (expr.Value < -90.0 || expr.Value > 90.0)
		{
			expr.Error = "Dec must be between -90°and 90°";
		}
	}

	protected virtual async Task<PlateSolveResult> DoCenter(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo().AtPark)
		{
			Notification.ShowError(Loc.Instance["LblTelescopeParkedWarning"]);
			throw new SequenceEntityFailedException(Loc.Instance["LblTelescopeParkedWarning"]);
		}
		progress?.Report(new ApplicationStatus
		{
			Status = Loc.Instance["LblSlew"]
		});
		Coordinates.Coordinates.RA = RAExpr.Value;
		Coordinates.Coordinates.Dec = DecExpr.Value;
		await telescopeMediator.SlewToCoordinatesAsync(Coordinates.Coordinates, token);
		DomeInfo info = ((IDeviceMediator<IDomeVM, IDomeConsumer, DomeInfo>)(object)domeMediator).GetInfo();
		if (((DeviceInfo)info).Connected && info.CanSetAzimuth && !domeFollower.IsFollowing)
		{
			progress.Report(new ApplicationStatus
			{
				Status = Loc.Instance["LblSynchronizingDome"]
			});
			Logger.Info("Centering Solver - Synchronize dome to scope since dome following is not enabled");
			if (!(await domeFollower.TriggerTelescopeSync()))
			{
				Notification.ShowWarning(Loc.Instance["LblDomeSyncFailureDuringCentering"]);
				Logger.Warning("Centering Solver - Synchronize dome operation didn't complete successfully. Moving on");
			}
		}
		progress?.Report(new ApplicationStatus
		{
			Status = string.Empty
		});
		IPlateSolver plateSolver = plateSolverFactory.GetPlateSolver(profileService.ActiveProfile.PlateSolveSettings);
		IPlateSolver blindSolver = plateSolverFactory.GetBlindSolver(profileService.ActiveProfile.PlateSolveSettings);
		ICenteringSolver centeringSolver = plateSolverFactory.GetCenteringSolver(plateSolver, blindSolver, imagingMediator, telescopeMediator, filterWheelMediator, domeMediator, domeFollower);
		CenterSolveParameter val = new CenterSolveParameter
		{
			Attempts = profileService.ActiveProfile.PlateSolveSettings.NumberOfAttempts,
			Binning = profileService.ActiveProfile.PlateSolveSettings.Binning
		};
		InputCoordinates coordinates = Coordinates;
		((PlateSolveParameter)val).Coordinates = ((coordinates != null) ? coordinates.Coordinates : null) ?? telescopeMediator.GetCurrentPosition();
		((PlateSolveParameter)val).DownSampleFactor = profileService.ActiveProfile.PlateSolveSettings.DownSampleFactor;
		((PlateSolveParameter)val).FocalLength = profileService.ActiveProfile.TelescopeSettings.FocalLength;
		((PlateSolveParameter)val).MaxObjects = profileService.ActiveProfile.PlateSolveSettings.MaxObjects;
		((PlateSolveParameter)val).PixelSize = profileService.ActiveProfile.CameraSettings.PixelSize;
		((CaptureSolverParameter)val).ReattemptDelay = TimeSpan.FromMinutes(profileService.ActiveProfile.PlateSolveSettings.ReattemptDelay);
		((PlateSolveParameter)val).Regions = profileService.ActiveProfile.PlateSolveSettings.Regions;
		((PlateSolveParameter)val).SearchRadius = profileService.ActiveProfile.PlateSolveSettings.SearchRadius;
		val.Threshold = profileService.ActiveProfile.PlateSolveSettings.Threshold;
		val.NoSync = profileService.ActiveProfile.TelescopeSettings.NoSync;
		((PlateSolveParameter)val).BlindFailoverEnabled = profileService.ActiveProfile.PlateSolveSettings.BlindFailoverEnabled;
		CenterSolveParameter val2 = val;
		CaptureSequence val3 = new CaptureSequence(profileService.ActiveProfile.PlateSolveSettings.ExposureTime, "SNAPSHOT", profileService.ActiveProfile.PlateSolveSettings.Filter, new BinningMode(profileService.ActiveProfile.PlateSolveSettings.Binning, profileService.ActiveProfile.PlateSolveSettings.Binning), 1);
		val3.Gain = profileService.ActiveProfile.PlateSolveSettings.Gain;
		return await centeringSolver.Center(val3, val2, PlateSolveStatusVM.Progress, progress, token);
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		IWindowService service = windowServiceFactory.Create();
		progress = PlateSolveStatusVM.CreateLinkedProgress(progress);
		service.Show((object)PlateSolveStatusVM, Loc.Instance["Lbl_SequenceItem_Platesolving_Center_Name"], ResizeMode.CanResize, WindowStyle.ToolWindow);
		try
		{
			bool stoppedGuiding = await guiderMediator.StopGuiding(token);
			PlateSolveResult result = await DoCenter(progress, token);
			if (stoppedGuiding)
			{
				await guiderMediator.StartGuiding(false, progress, token);
			}
			if (!result.Success)
			{
				throw new SequenceEntityFailedException(Loc.Instance["LblPlatesolveFailed"]);
			}
		}
		finally
		{
			service.DelayedClose(TimeSpan.FromSeconds(10.0));
		}
	}

	public override void AfterParentChanged()
	{
		RAExpr.Validate();
		DecExpr.Validate();
		Validate();
	}

	public virtual bool Validate()
	{
		List<string> list = new List<string>();
		if (!((DeviceInfo)((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblTelescopeNotConnected"]);
		}
		Expr.AddExprIssues(list, RAExpr, DecExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(32, 3);
		defaultInterpolatedStringHandler.AppendLiteral("Category: ");
		defaultInterpolatedStringHandler.AppendFormatted(this.Category);
		defaultInterpolatedStringHandler.AppendLiteral(", Item: ");
		defaultInterpolatedStringHandler.AppendFormatted("Center");
		defaultInterpolatedStringHandler.AppendLiteral(", Coordinates ");
		InputCoordinates coordinates = Coordinates;
		defaultInterpolatedStringHandler.AppendFormatted<Coordinates>((coordinates != null) ? coordinates.Coordinates : null);
		return defaultInterpolatedStringHandler.ToStringAndClear();
	}
}
