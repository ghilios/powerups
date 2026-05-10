using System;
using System.Collections.ObjectModel;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;

namespace WhenPlugin.When;

/// <summary>View-model for one row in the Powerups dock panel — a pinned expression with display options.</summary>
public class DockableExpr : Expr
{
	public static SequenceRootContainer PseudoRoot = new SequenceRootContainer();

	private bool isOpen;

	private string displayType = "Numeric";

	private string conversionType = "None";

	private const long ONE_YEAR = 31536000L;

	public override string Expression
	{
		get
		{
			return base.Expression;
		}
		set
		{
			base.Expression = value;
			if (value != null && value.Length == 0)
			{
				WhenPluginDockable.RemoveExpr(this);
			}
			WhenPluginDockable.SaveDockableExprs();
			this.RaisePropertyChanged("IsEditable");
		}
	}

	public override double Value
	{
		get
		{
			return base.Value;
		}
		set
		{
			base.Value = value;
			this.RaisePropertyChanged("IsEditable");
		}
	}

	public override string Error
	{
		get
		{
			return base.Error;
		}
		set
		{
			base.Error = value;
			this.RaisePropertyChanged("IsEditable");
		}
	}

	public bool IsEditable
	{
		get
		{
			ISequenceEntity runningItem = (ISequenceEntity)WhenPlugin.GetRunningItem();
			if (runningItem != null)
			{
				base.SequenceEntity = runningItem;
			}
			return Symbol.FindSymbol(Expression, ((IDroppable)base.SequenceEntity).Parent) != null;
		}
		set
		{
		}
	}

	public bool IsOpen
	{
		get
		{
			return isOpen;
		}
		set
		{
			isOpen = value;
			this.RaisePropertyChanged("IsOpen");
		}
	}

	public string DisplayType
	{
		get
		{
			return displayType;
		}
		set
		{
			displayType = value;
			this.RaisePropertyChanged("DockableValue");
			WhenPluginDockable.SaveDockableExprs();
		}
	}

	public string ConversionType
	{
		get
		{
			return conversionType;
		}
		set
		{
			conversionType = value;
			this.RaisePropertyChanged("DockableValue");
			WhenPluginDockable.SaveDockableExprs();
		}
	}

	public string DockableValue
	{
		get
		{
			Evaluate();
			if (Error != null)
			{
				return Error;
			}
			if (DisplayType.Equals("Numeric"))
			{
				if (Value == double.NegativeInfinity)
				{
					return base.StringValue;
				}
				if (ConversionType.Equals("C to F"))
				{
					return Math.Round(32.0 + Value * 9.0 / 5.0, 2) + "° F";
				}
				if (ConversionType.Equals("m/s to mph"))
				{
					return Math.Round(Value * 2.237, 2) + " mph";
				}
				if (ConversionType.Equals("kph to mph"))
				{
					return Math.Round(Value * 0.621, 2) + " mph";
				}
				if (ConversionType.Equals("hPa to inhg"))
				{
					return Math.Round(Value * 0.0295, 2) + "\" hg";
				}
				return ExprValueString(Math.Round(Value, 2));
			}
			if (DisplayType.Equals("Boolean"))
			{
				if (Value != 0.0)
				{
					return "True";
				}
				return "False";
			}
			FilterWheelInfo info = ((IDeviceMediator<IFilterWheelVM, IFilterWheelConsumer, FilterWheelInfo>)(object)WhenPlugin.FilterWheelMediator).GetInfo();
			if (info == null || !((DeviceInfo)info).Connected)
			{
				return "Not connected";
			}
			ObserveAllCollection<FilterInfo> filterWheelFilters = WhenPlugin.ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters;
			if (Value < (double)((Collection<FilterInfo>)filterWheelFilters).Count)
			{
				return ((Collection<FilterInfo>)filterWheelFilters)[(int)Value].Name;
			}
			return "No filter";
		}
	}

	public DockableExpr(string expression)
		: base((ISequenceEntity)new SetVariable(), expression)
	{
		((IDroppable)base.SequenceEntity).AttachNewParent((ISequenceContainer)PseudoRoot);
	}

	public static string ExprValueString(double value)
	{
		long num = DateTimeOffset.Now.ToUnixTimeSeconds() - 31536000;
		long num2 = num + 63072000;
		if (value > (double)num && value < (double)num2)
		{
			DateTime dateTime = Expr.ConvertFromUnixTimestamp(value).ToLocalTime();
			if (dateTime.Day == DateTime.Now.Day + 1)
			{
				return dateTime.ToShortTimeString() + " tomorrow";
			}
			if (dateTime.Day == DateTime.Now.Day - 1)
			{
				return dateTime.ToShortTimeString() + " yesterday";
			}
			return dateTime.ToShortTimeString();
		}
		return value.ToString();
	}
}
