using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyFocuser;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Moves the focuser to an absolute position computed from an expression.</summary>
[ExportMetadata("Name", "Move Focuser Absolute +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Focuser_MoveFocuserAbsolute_Description")]
[ExportMetadata("Icon", "MoveFocuserSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class MoveFocuserAbsolute : SequenceItem, IValidatable
{
	private IFocuserMediator focuserMediator;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr PExpr { get; set; }

	[JsonProperty]
	public string RelativePositionExpr
	{
		get
		{
			return null;
		}
		set
		{
			PExpr.Expression = value;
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
	public MoveFocuserAbsolute(IFocuserMediator focuserMediator)
	{
		this.focuserMediator = focuserMediator;
		PExpr = new Expr((ISequenceEntity)this);
	}

	private MoveFocuserAbsolute(MoveFocuserAbsolute cloneMe)
		: this(cloneMe.focuserMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
		PExpr = new Expr((ISequenceEntity)this, cloneMe.PExpr.Expression, "Integer");
		PExpr.Default = 0.0;
	}

	public override object Clone()
	{
		return new MoveFocuserAbsolute(this);
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return focuserMediator.MoveFocuser((int)PExpr.Value, token);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (!((DeviceInfo)((IDeviceMediator<IFocuserVM, IFocuserConsumer, FocuserInfo>)(object)focuserMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblFocuserNotConnected"]);
		}
		Expr.AddExprIssues(list, PExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		Validate();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"MoveFocuserAbsolute"}, Position: {PExpr.Value}";
	}
}
