using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Cools the camera to a target temperature given by an expression, optionally with a per-second cooldown rate.</summary>
[ExportMetadata("Name", "Cool Camera +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Camera_CoolCamera_Description")]
[ExportMetadata("Icon", "SnowflakeSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class CoolCamera : SequenceItem, IValidatable
{
	private IProfileService profileService;

	private ICameraMediator cameraMediator;

	private ICameraSettings cameraSettings;

	private Expr _TempExpr;

	private Expr _DurExpr;

	private IList<string> issues = new List<string>();

	private static string BAD_TEMPERATURE = "Temperature must be between -30C and 30C";

	public ICameraSettings CameraSettings
	{
		get
		{
			if (!cameraSettings.Temperature.HasValue)
			{
				cameraSettings.Temperature = 0.0;
			}
			return cameraSettings;
		}
		private set
		{
			cameraSettings = value;
			this.RaisePropertyChanged("CameraSettings");
		}
	}

	[JsonProperty]
	public Expr TempExpr
	{
		get
		{
			return _TempExpr;
		}
		set
		{
			_TempExpr = value;
			this.RaisePropertyChanged("TempExpr");
		}
	}

	[JsonProperty]
	public Expr DurExpr
	{
		get
		{
			return _DurExpr;
		}
		set
		{
			_DurExpr = value;
			this.RaisePropertyChanged("DurExpr");
		}
	}

	[JsonProperty]
	public string TemperatureExpr
	{
		get
		{
			return null;
		}
		set
		{
			TempExpr.Expression = value;
			this.RaisePropertyChanged("TempExpr");
		}
	}

	[JsonProperty]
	public string DurationExpr
	{
		get
		{
			return null;
		}
		set
		{
			DurExpr.Expression = value;
			this.RaisePropertyChanged("DurExpr");
		}
	}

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
	public CoolCamera(IProfileService profileService, ICameraMediator cameraMediator)
	{
		this.cameraMediator = cameraMediator;
		this.profileService = profileService;
		CameraSettings = profileService.ActiveProfile.CameraSettings;
		TempExpr = new Expr((ISequenceEntity)this);
		DurExpr = new Expr((ISequenceEntity)this);
	}

	private CoolCamera(CoolCamera cloneMe)
		: this(cloneMe.profileService, cloneMe.cameraMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		CoolCamera coolCamera = new CoolCamera(this);
		coolCamera.TempExpr = new Expr((ISequenceEntity)coolCamera, TempExpr.Expression);
		coolCamera.TempExpr.Setter = ValidateTemperature;
		coolCamera.DurExpr = new Expr((ISequenceEntity)coolCamera, DurExpr.Expression);
		coolCamera.DurExpr.Default = 0.0;
		return coolCamera;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return cameraMediator.CoolCamera(TempExpr.Value, TimeSpan.FromMinutes(DurExpr.Value), progress, token);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		CameraInfo info = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)cameraMediator).GetInfo();
		if (!((DeviceInfo)info).Connected)
		{
			list.Add(Loc.Instance["LblCameraNotConnected"]);
		}
		else if (!info.CanSetTemperature)
		{
			list.Add(Loc.Instance["Lbl_SequenceItem_Validation_CameraCannotSetTemperature"]);
		}
		if (cameraSettings.Temperature.HasValue)
		{
			TempExpr.Default = cameraSettings.Temperature.Value;
		}
		DurExpr.Default = cameraSettings.CoolingDuration;
		Expr.AddExprIssues(list, TempExpr, DurExpr);
		if (!double.IsNaN(TempExpr.Value) && (TempExpr.Value < -40.0 || TempExpr.Value > 30.0))
		{
			list.Add(BAD_TEMPERATURE);
		}
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public void ValidateTemperature(Expr expr)
	{
		if (expr.Value < -40.0 || expr.Value > 30.0)
		{
			expr.Error = "Must be between -40 and 30";
		}
	}

	public override TimeSpan GetEstimatedDuration()
	{
		if (!(DurExpr.Value > 0.0))
		{
			return TimeSpan.FromMinutes(1.0);
		}
		return TimeSpan.FromMinutes(DurExpr.Value);
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"CoolCamera"}, Temperature: {TempExpr.Value}, Duration: {DurExpr.Value}";
	}
}
