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
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Slews the mount to an Alt/Az pair computed by expressions.</summary>
[ExportMetadata("Name", "Slew to Alt/Az +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Telescope_SlewScopeToAltAz_Description")]
[ExportMetadata("Icon", "SlewToAltAzSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SlewToAltAz : SequenceItem, IValidatable
{
	private IProfileService profileService;

	private ITelescopeMediator telescopeMediator;

	private IGuiderMediator guiderMediator;

	private Expr _AltExpr;

	private Expr _AzExpr;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr AltExpr
	{
		get
		{
			return _AltExpr;
		}
		set
		{
			_AltExpr = value;
			this.RaisePropertyChanged("AltExpr");
		}
	}

	[JsonProperty]
	public Expr AzExpr
	{
		get
		{
			return _AzExpr;
		}
		set
		{
			_AzExpr = value;
			this.RaisePropertyChanged("AzExpr");
		}
	}

	[JsonProperty]
	public InputTopocentricCoordinates Coordinates { get; set; }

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
	public SlewToAltAz(ITelescopeMediator telescopeMediator, IGuiderMediator guiderMediator, IProfileService profileService)
	{
		this.telescopeMediator = telescopeMediator;
		this.guiderMediator = guiderMediator;
		this.profileService = profileService;
		Coordinates = new InputTopocentricCoordinates(Angle.ByDegree(profileService.ActiveProfile.AstrometrySettings.Latitude), Angle.ByDegree(profileService.ActiveProfile.AstrometrySettings.Longitude));
		AltExpr = new Expr((ISequenceEntity)this);
		AzExpr = new Expr((ISequenceEntity)this);
	}

	private SlewToAltAz(SlewToAltAz cloneMe)
		: this(cloneMe.telescopeMediator, cloneMe.guiderMediator, cloneMe.profileService)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		SlewToAltAz obj = new SlewToAltAz(this)
		{
			Coordinates = new InputTopocentricCoordinates(Coordinates.Coordinates.Copy())
		};
		obj.AltExpr = new Expr((ISequenceEntity)obj, AltExpr.Expression);
		obj.AltExpr.Setter = AltSetter;
		obj.AzExpr = new Expr((ISequenceEntity)obj, AzExpr.Expression);
		obj.AzExpr.Setter = AzSetter;
		return obj;
	}

	public void AzSetter(Expr expr)
	{
		expr.Error = null;
		if (expr.Value < 0.0 || expr.Value > 360.0)
		{
			expr.Error = "Azimuth must be between 0° and 360°";
		}
	}

	public void AltSetter(Expr expr)
	{
		expr.Error = null;
		if (expr.Value > 90.0 || expr.Value < 0.0)
		{
			expr.Error = "Altitude must be between 0° and 90°";
		}
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo().AtPark)
		{
			Notification.ShowError(Loc.Instance["LblTelescopeParkedWarning"]);
			throw new SequenceEntityFailedException(Loc.Instance["LblTelescopeParkedWarning"]);
		}
		bool stoppedGuiding = await guiderMediator.StopGuiding(token);
		Coordinates.Coordinates.Altitude = Angle.ByDegree(AltExpr.Value);
		Coordinates.Coordinates.Azimuth = Angle.ByDegree(AzExpr.Value);
		await telescopeMediator.SlewToCoordinatesAsync(Coordinates.Coordinates, token);
		if (stoppedGuiding)
		{
			await guiderMediator.StartGuiding(false, progress, token);
		}
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (!((DeviceInfo)((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblTelescopeNotConnected"]);
		}
		Expr.AddExprIssues(list, AltExpr, AzExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"SlewToRADec"}, Coordinates: {Coordinates}";
	}
}
