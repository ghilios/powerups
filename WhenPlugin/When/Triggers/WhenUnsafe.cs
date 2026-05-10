using System.ComponentModel.Composition;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.WPF.Base.Interfaces.Mediator;

namespace WhenPlugin.When;

/// <summary>When-style trigger that fires within seconds of the safety monitor reporting Unsafe.</summary>
[ExportMetadata("Name", "When Becomes Unsafe")]
[ExportMetadata("Description", "Runs a customizable set of instructions within seconds of an 'Unsafe' condition being recognized.")]
[ExportMetadata("Icon", "ShieldSVG")]
[ExportMetadata("Category", "Powerups (Safety)")]
[Export(typeof(ISequenceTrigger))]
public class WhenUnsafe : When
{
	public static bool WasSafe = true;

	public static ISequenceItem RunningItem = null;

	[ImportingConstructor]
	public WhenUnsafe(ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator, IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator, IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator)
		: base(safetyMediator, sequenceMediator, applicationStatusMediator, switchMediator, weatherMediator, cameraMediator, telescopeMediator)
	{
	}

	protected WhenUnsafe(WhenUnsafe cloneMe)
		: base(cloneMe.safetyMediator, cloneMe.sequenceMediator, cloneMe.applicationStatusMediator, cloneMe.switchMediator, cloneMe.weatherMediator, cloneMe.cameraMediator, cloneMe.telescopeMediator)
	{
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceTrigger)cloneMe);
			base.Instructions = cloneMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = cloneMe.Name;
			((SequenceItem)base.Instructions).Icon = cloneMe.Icon;
		}
	}

	public override object Clone()
	{
		return new WhenUnsafe(this);
	}

	protected bool IsActive()
	{
		if (ItemUtility.IsInRootContainer(this.Parent) && (int)((ISequenceEntity)this.Parent).Status == 1)
		{
			return (int)this.Status != 5;
		}
		return false;
	}

	public override string ToString()
	{
		return "Trigger: WhenUnsafe";
	}

	public static bool CheckSafe(ISequenceEntity item, ISafetyMonitorMediator safetyMediator)
	{
		SafetyMonitorInfo info = ((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)safetyMediator).GetInfo();
		bool flag = ((DeviceInfo)info).Connected && info.IsSafe;
		if (!flag && WasSafe)
		{
			Logger.Info("IsSafe is now FALSE; connected = " + ((DeviceInfo)info).Connected + ", IsSafe = " + info.IsSafe);
		}
		else if (flag && !WasSafe)
		{
			Logger.Info("IsSafe is TRUE");
		}
		WasSafe = flag;
		Symbol symbol = Symbol.FindSymbol("SAFE", ((IDroppable)item).Parent);
		if (symbol != null && !(symbol is SetVariable { Executed: false }))
		{
			Symbol.LogOnce("SAFE is defined with value: " + symbol.Expr.Value);
			SPLogger.Debug("SAFE is defined with value: " + symbol.Expr.Value);
			return symbol.Expr.Value != 0.0;
		}
		return flag;
	}

	public override bool Check()
	{
		return CheckSafe((ISequenceEntity)this, safetyMediator);
	}
}
