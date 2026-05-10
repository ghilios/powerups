using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyDome;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Slews the dome to an azimuth computed by an expression.</summary>
[ExportMetadata("Name", "Slew Dome Azimuth +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Dome_SetDomeAzimuth_Description")]
[ExportMetadata("Icon", "RotatorSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SlewDomeAzimuth : SequenceItem, IValidatable
{
	private IDomeMediator domeMediator;

	private IList<string> issues = new List<string>();

	private Expr _AzExpr;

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
	public SlewDomeAzimuth(IDomeMediator domeMediator)
	{
		this.domeMediator = domeMediator;
		AzExpr = new Expr((ISequenceEntity)this);
	}

	private SlewDomeAzimuth(SlewDomeAzimuth cloneMe)
		: this(cloneMe.domeMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		SlewDomeAzimuth slewDomeAzimuth = new SlewDomeAzimuth(this);
		slewDomeAzimuth.AzExpr = new Expr((ISequenceEntity)slewDomeAzimuth, AzExpr.Expression);
		return slewDomeAzimuth;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return domeMediator.SlewToAzimuth(AzExpr.Value, token);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		DomeInfo info = ((IDeviceMediator<IDomeVM, IDomeConsumer, DomeInfo>)(object)domeMediator).GetInfo();
		if (!((DeviceInfo)info).Connected)
		{
			list.Add(Loc.Instance["LblDomeNotConnected"]);
		}
		else if (!info.CanSetAzimuth)
		{
			list.Add(Loc.Instance["LblDomeCannotSetAzimuth"]);
		}
		Expr.AddExprIssues(list, AzExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"SlewDomeAzimuth"}, Azimuth: {AzExpr.ValueString}°";
	}
}
