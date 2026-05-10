using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyRotator;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Moves the rotator to a mechanical angle computed from an expression.</summary>
[ExportMetadata("Name", "Rotate by Mechanical Angle +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Rotator_MoveRotatorMechanical_Description")]
[ExportMetadata("Icon", "RotatorSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class MoveRotatorMechanical : SequenceItem, IValidatable
{
	private IRotatorMediator rotatorMediator;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr RExpr { get; set; }

	public float MechanicalPosition
	{
		get
		{
			return 0f;
		}
		set
		{
			RExpr.Expression = ((double)value).ToString();
			this.RaisePropertyChanged("MechanicalPosition");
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
	public MoveRotatorMechanical(IRotatorMediator RotatorMediator)
	{
		rotatorMediator = RotatorMediator;
		RExpr = new Expr((ISequenceEntity)this);
	}

	private MoveRotatorMechanical(MoveRotatorMechanical cloneMe)
		: this(cloneMe.rotatorMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
		RExpr = new Expr((ISequenceEntity)this, cloneMe.RExpr.Expression);
		RExpr.Setter = ValidateAngle;
		RExpr.Default = 0.0;
	}

	public override object Clone()
	{
		return new MoveRotatorMechanical(this);
	}

	public void ValidateAngle(Expr expr)
	{
		if (expr.Value < 0.0 || expr.Value >= 360.0)
		{
			expr.Error = "Must be between 0 and 360 degrees";
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return rotatorMediator.MoveMechanical((float)RExpr.Value, token);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (!((DeviceInfo)((IDeviceMediator<IRotatorVM, IRotatorConsumer, RotatorInfo>)(object)rotatorMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblRotatorNotConnected"]);
		}
		Expr.AddExprIssues(list, RExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"MoveRotatorMechanical"}, Mechanical Position: {RExpr.Value}";
	}
}
