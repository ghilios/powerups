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
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Slews the mount to an RA/Dec pair computed by expressions.</summary>
[ExportMetadata("Name", "Slew to RA/Dec +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Telescope_SlewScopeToRaDec_Description")]
[ExportMetadata("Icon", "SlewToRaDecSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SlewToRADec : SequenceItem, IValidatable
{
	private ITelescopeMediator telescopeMediator;

	private IGuiderMediator guiderMediator;

	private Expr _RAExpr;

	private Expr _DecExpr;

	private IList<string> issues = new List<string>();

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
	public SlewToRADec(ITelescopeMediator telescopeMediator, IGuiderMediator guiderMediator)
	{
		this.telescopeMediator = telescopeMediator;
		this.guiderMediator = guiderMediator;
		Coordinates = new InputCoordinates();
		RAExpr = new Expr((ISequenceEntity)this);
		DecExpr = new Expr((ISequenceEntity)this);
	}

	private SlewToRADec(SlewToRADec cloneMe)
		: this(cloneMe.telescopeMediator, cloneMe.guiderMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		SlewToRADec slewToRADec = new SlewToRADec(this);
		InputCoordinates coordinates = Coordinates;
		slewToRADec.Coordinates = ((coordinates != null) ? coordinates.Clone() : null);
		slewToRADec.RAExpr = new Expr((ISequenceEntity)slewToRADec, RAExpr.Expression);
		slewToRADec.RAExpr.Setter = RASetter;
		slewToRADec.DecExpr = new Expr((ISequenceEntity)slewToRADec, DecExpr.Expression);
		slewToRADec.DecExpr.Setter = DecSetter;
		return slewToRADec;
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

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo().AtPark)
		{
			Notification.ShowError(Loc.Instance["LblTelescopeParkedWarning"]);
			throw new SequenceEntityFailedException(Loc.Instance["LblTelescopeParkedWarning"]);
		}
		bool stoppedGuiding = await guiderMediator.StopGuiding(token);
		Coordinates.Coordinates.Dec = DecExpr.Value;
		Coordinates.Coordinates.RA = RAExpr.Value;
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
		Expr.AddExprIssues(list, RAExpr, DecExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"SlewToAltAz"}, Coordinates: {Coordinates}";
	}
}
