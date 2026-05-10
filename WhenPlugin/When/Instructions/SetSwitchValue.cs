using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MySwitch;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Sets a switch device's value via an expression-driven write.</summary>
[ExportMetadata("Name", "Set Switch Value +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Switch_SetSwitchValue_Description")]
[ExportMetadata("Icon", "ButtonSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SetSwitchValue : SequenceItem, IValidatable
{
	private ISwitchMediator switchMediator;

	private Expr _ValueExpr;

	private IList<string> issues = new List<string>();

	private short switchIndex;

	private IWritableSwitch selectedSwitch;

	private ReadOnlyCollection<IWritableSwitch> writableSwitches;

	[JsonProperty]
	public Expr ValueExpr
	{
		get
		{
			return _ValueExpr;
		}
		set
		{
			_ValueExpr = value;
			value.Evaluate();
			this.RaisePropertyChanged("ValueExpr");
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

	public double Value
	{
		get
		{
			return 0.0;
		}
		set
		{
		}
	}

	[JsonProperty]
	public short SwitchIndex
	{
		get
		{
			return switchIndex;
		}
		set
		{
			if (value > -1)
			{
				switchIndex = value;
				this.RaisePropertyChanged("SwitchIndex");
			}
		}
	}

	[JsonIgnore]
	public IWritableSwitch SelectedSwitch
	{
		get
		{
			return selectedSwitch;
		}
		set
		{
			selectedSwitch = value;
			SwitchIndex = (short)(WritableSwitches?.IndexOf(selectedSwitch) ?? (-1));
			if (ValueExpr != null)
			{
				ValueExpr.Error = null;
			}
			this.RaisePropertyChanged("SelectedSwitch");
		}
	}

	public ReadOnlyCollection<IWritableSwitch> WritableSwitches
	{
		get
		{
			return writableSwitches;
		}
		set
		{
			writableSwitches = value;
			this.RaisePropertyChanged("WritableSwitches");
		}
	}

	[ImportingConstructor]
	public SetSwitchValue(ISwitchMediator switchMediator)
	{
		this.switchMediator = switchMediator;
		WritableSwitches = new ReadOnlyCollection<IWritableSwitch>(CreateDummyList());
		SelectedSwitch = WritableSwitches.First();
		ValueExpr = new Expr((ISequenceEntity)this);
	}

	private SetSwitchValue(SetSwitchValue cloneMe)
		: this(cloneMe.switchMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		SetSwitchValue setSwitchValue = new SetSwitchValue(this);
		setSwitchValue.ValueExpr = new Expr((ISequenceEntity)setSwitchValue, ValueExpr.Expression);
		setSwitchValue.ValueExpr.Setter = ValueSetter;
		setSwitchValue.SwitchIndex = SwitchIndex;
		return setSwitchValue;
	}

	public void ValueSetter(Expr expr)
	{
		if (this.Parent == null && expr.SequenceEntity is SetSwitchValue setSwitchValue)
		{
			this.AttachNewParent(((IDroppable)expr.SequenceEntity).Parent);
			SwitchIndex = setSwitchValue.SwitchIndex;
		}
		if (SwitchIndex != -1 && WritableSwitches[SwitchIndex] != SelectedSwitch)
		{
			SelectedSwitch = WritableSwitches[SwitchIndex];
		}
		expr.Error = null;
		if (expr.Value < SelectedSwitch.Minimum || expr.Value > SelectedSwitch.Maximum)
		{
			expr.Error = "Value must be between " + SelectedSwitch.Minimum + " and " + SelectedSwitch.Maximum;
		}
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		Validate();
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		ValueExpr.Evaluate();
		return switchMediator.SetSwitchValue(switchIndex, ValueExpr.Value, progress, token);
	}

	private IList<IWritableSwitch> CreateDummyList()
	{
		List<IWritableSwitch> list = new List<IWritableSwitch>();
		for (short num = 0; num < 20; num++)
		{
			list.Add((IWritableSwitch)new DummySwitch((short)(num + 1)));
		}
		return list;
	}

	public bool Validate()
	{
		try
		{
			List<string> list = new List<string>();
			SwitchInfo info = ((IDeviceMediator<ISwitchVM, ISwitchConsumer, SwitchInfo>)(object)switchMediator).GetInfo();
			if (info == null || !((DeviceInfo)info).Connected)
			{
				if (!(WritableSwitches.FirstOrDefault() is DummySwitch))
				{
					WritableSwitches = new ReadOnlyCollection<IWritableSwitch>(CreateDummyList());
				}
				list.Add(Loc.Instance["LblSwitchNotConnected"]);
			}
			else if (WritableSwitches.Count > 0)
			{
				if (WritableSwitches.FirstOrDefault() is DummySwitch)
				{
					WritableSwitches = info.WritableSwitches;
					if (switchIndex >= 0 && WritableSwitches.Count > switchIndex)
					{
						SelectedSwitch = WritableSwitches[switchIndex];
					}
					else
					{
						SelectedSwitch = null;
					}
				}
			}
			else
			{
				SelectedSwitch = null;
				list.Add(Loc.Instance["Lbl_SequenceItem_Validation_NoWritableSwitch"]);
			}
			if (switchIndex >= 0 && WritableSwitches.Count > switchIndex && WritableSwitches[switchIndex] != SelectedSwitch)
			{
				SelectedSwitch = WritableSwitches[switchIndex];
			}
			IWritableSwitch val = SelectedSwitch;
			if (val == null)
			{
				list.Add(string.Format(Loc.Instance["Lbl_SequenceItem_Validation_NoSwitchSelected"]));
			}
			else if (ValueExpr.Value < val.Minimum || ValueExpr.Value > val.Maximum)
			{
				list.Add(string.Format(Loc.Instance["Lbl_SequenceItem_Validation_InvalidSwitchValue"], val.Minimum, val.Maximum, val.StepSize));
			}
			Expr.AddExprIssues(list, ValueExpr);
			Issues = list;
			this.RaisePropertyChanged("Issues");
			return Issues.Count == 0;
		}
		catch (Exception ex)
		{
			Issues = new List<string> { "An unexpected error occurred" };
			Logger.Error(ex);
			return false;
		}
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"SetSwitchValue"}, SwitchIndex {SwitchIndex}, Value: {ValueExpr.Value}";
	}
}
