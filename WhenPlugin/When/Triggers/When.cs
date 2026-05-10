using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;
using NINA.WPF.Base.Interfaces.Mediator;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Abstract base for the 'When ...' trigger family. Holds the IfContainer that runs in response.</summary>
[ExportMetadata("Name", "When Becomes Unsafe")]
[ExportMetadata("Description", "Runs a customizable set of instructions within seconds of an 'Unsafe' condition being recognized.")]
[ExportMetadata("Icon", "ShieldSVG")]
[JsonObject(MemberSerialization.OptIn)]
public abstract class When : SequenceTrigger, IValidatable, IDSOTargetProxy
{
	protected ISafetyMonitorMediator safetyMediator;

	protected ISequenceMediator sequenceMediator;

	protected ISequenceNavigationVM sequenceNavigationVM;

	protected IApplicationStatusMediator applicationStatusMediator;

	protected ISwitchMediator switchMediator;

	protected IWeatherDataMediator weatherMediator;

	protected ICameraMediator cameraMediator;

	protected ITelescopeMediator telescopeMediator;

	protected int whenId;

	private static int WhenCounter;

	public static bool inFlight;

	private bool isSafe;

	private bool iInterrupt = true;

	private IList<string> issues = new List<string>();

	private bool stopped;

	private ISequenceItem RunningItem;

	private ISequenceContainer LoopTerminator;

	private ISequenceItem NextItem;

	private ISequenceItem PreviousItem;

	public InputTarget Target;

	public bool InFlight
	{
		get
		{
			return inFlight;
		}
		protected set
		{
			inFlight = value;
			this.RaisePropertyChanged("InFlight");
		}
	}

	public ConditionWatchdog ConditionWatchdog { get; set; }

	[JsonProperty]
	public IfContainer Instructions { get; protected set; }

	public bool IsSafe
	{
		get
		{
			return isSafe;
		}
		protected set
		{
			isSafe = value;
			this.RaisePropertyChanged("IsSafe");
		}
	}

	[JsonProperty]
	public bool Interrupt
	{
		get
		{
			return iInterrupt;
		}
		set
		{
			iInterrupt = value;
			this.RaisePropertyChanged("Interrupt");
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

	public string StartStop
	{
		get
		{
			if (!Stopped || !InFlight)
			{
				if (!Stopped)
				{
					return "Pause";
				}
				return "Restart";
			}
			return "Reset Trigger";
		}
		set
		{
		}
	}

	public bool Stopped
	{
		get
		{
			return stopped;
		}
		set
		{
			stopped = value;
			this.RaisePropertyChanged("StartStop");
		}
	}

	private ConditionWatchdog LoopWatchdog { get; set; }

	private bool Triggered { get; set; }

	private bool Critical { get; set; }

	[ImportingConstructor]
	public When(ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator, IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator, IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator)
	{
		this.safetyMediator = safetyMediator;
		this.sequenceMediator = sequenceMediator;
		this.applicationStatusMediator = applicationStatusMediator;
		this.switchMediator = switchMediator;
		this.weatherMediator = weatherMediator;
		this.cameraMediator = cameraMediator;
		this.telescopeMediator = telescopeMediator;
		ConditionWatchdog = new ConditionWatchdog(InterruptWhen, TimeSpan.FromSeconds(5.0));
		Instructions = new IfContainer();
		Instructions.AttachNewParent(this.Parent);
		Instructions.PseudoParent = (ISequenceEntity)this;
		Instructions.Name = this.Name;
		Instructions.Icon = this.Icon;
		foreach (FieldInfo runtimeField in ((object)sequenceMediator).GetType().GetRuntimeFields())
		{
			if (runtimeField.Name.Equals("sequenceNavigation"))
			{
				sequenceNavigationVM = (ISequenceNavigationVM)runtimeField.GetValue(sequenceMediator);
			}
		}
	}

	protected When(When cloneMe)
		: this(cloneMe.safetyMediator, cloneMe.sequenceMediator, cloneMe.applicationStatusMediator, cloneMe.switchMediator, cloneMe.weatherMediator, cloneMe.cameraMediator, cloneMe.telescopeMediator)
	{
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceTrigger)cloneMe);
			Instructions = cloneMe.Instructions.Clone();
			Instructions.AttachNewParent(this.Parent);
			Instructions.PseudoParent = (ISequenceEntity)this;
			Instructions.Name = cloneMe.Name;
			Instructions.Icon = cloneMe.Icon;
			whenId = ++WhenCounter;
		}
	}

	public override void Initialize()
	{
		this.Initialize();
		Instructions.Initialize();
	}

	protected void CommonValidate()
	{
		if (Instructions.PseudoParent == null)
		{
			Instructions.PseudoParent = (ISequenceEntity)this;
		}
		if (Instructions.Parent != this.Parent)
		{
			Instructions.AttachNewParent(this.Parent);
		}
		foreach (ISequenceItem item in Instructions.Items)
		{
			IValidatable val = (item as IValidatable);
			if (val != null)
			{
				val.Validate();
			}
		}
	}

	public bool Validate()
	{
		CommonValidate();
		List<string> list = new List<string>();
		foreach (ISequenceItem item in Instructions.Items)
		{
			IValidatable val = (item as IValidatable);
			if (val != null)
			{
				val.Validate();
			}
		}
		Issues = list;
		return list.Count == 0;
	}

	public abstract bool Check();

	public override void AfterParentChanged()
	{
		if (this.Parent == null)
		{
			this.SequenceBlockTeardown();
			return;
		}
		Instructions.AttachNewParent(this.Parent);
		if ((int)((ISequenceEntity)this.Parent).Status == 1)
		{
			this.SequenceBlockInitialize();
		}
	}

	public override void SequenceBlockTeardown()
	{
		try
		{
			Logger.Info("Teardown; shutting down watchdog");
			ConditionWatchdog conditionWatchdog = ConditionWatchdog;
			if (conditionWatchdog != null)
			{
				conditionWatchdog.Cancel();
			}
		}
		catch
		{
		}
	}

	public override void SequenceBlockInitialize()
	{
		Logger.Info("Initialize; starting watchdog");
		ConditionWatchdog conditionWatchdog = ConditionWatchdog;
		if (conditionWatchdog != null)
		{
			conditionWatchdog.Start();
		}
	}

	private void UpdateChildren(ISequenceContainer c)
	{
		foreach (ISequenceItem item in c.Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
	}

	private bool CanContinue(ISequenceContainer container, ISequenceItem previousItem, ISequenceItem nextItem)
	{
		IConditionable val = (container as IConditionable);
		bool flag = false;
		List<ISequenceCondition> list = ((val == null) ? null : val.GetConditionsSnapshot()?.Where((ISequenceCondition x) => (int)((ISequenceEntity)x).Status != 5).ToList());
		if (list != null && list.Count > 0)
		{
			flag = val.CheckConditions(previousItem, nextItem);
			if (!flag)
			{
				LoopTerminator = container;
			}
		}
		else
		{
			flag = container.Iterations < 1;
		}
		if (((IDroppable)container).Parent != null)
		{
			flag = flag && CanContinue(((IDroppable)container).Parent, previousItem, nextItem);
		}
		return flag;
	}

	private void CheckSlewing()
	{
		TelescopeInfo info = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo();
		Logger.Warning("CheckSlewing, WhenUnsafe = " + (this is WhenUnsafe) + ", Connected = " + ((DeviceInfo)info).Connected + ", CanSlew = " + info.CanSlew + ", info.Slewing = " + info.Slewing);
		if (!(this is WhenUnsafe) || !((DeviceInfo)info).Connected || !info.CanSlew || !info.Slewing)
		{
			return;
		}
		try
		{
			Logger.Warning("WBU, mount slewing; attempting to stop the slew");
			telescopeMediator.StopSlew();
			int num = 10;
			while (info.Slewing && --num > 0)
			{
				Thread.Sleep(1000);
				info = ((IDeviceMediator<ITelescopeVM, ITelescopeConsumer, TelescopeInfo>)(object)telescopeMediator).GetInfo();
			}
			if (info.Slewing)
			{
				Logger.Warning("WBU, timeout out after continuing to slew for 10 seconds");
			}
		}
		catch (Exception ex)
		{
			Logger.Warning("WBU, can't stop telescope slew: " + ex);
		}
	}

	private async Task InterruptWhen()
	{
		Logger.Trace("*When Interrupt*");
		if (!sequenceMediator.Initialized || !sequenceMediator.IsAdvancedSequenceRunning() || !Interrupt)
		{
			return;
		}
		if (InFlight || Triggered || Critical)
		{
			if (RunningItem != null)
			{
				ISequenceContainer parent = ((IDroppable)RunningItem).Parent;
				if (parent != null)
				{
					LoopTerminator = null;
					if (!CanContinue(parent, PreviousItem, NextItem))
					{
						Logger.Info("Interrupted instruction's loop has terminated.  Stopping WBU Parent, " + (object)this.Parent);
						this.Parent.Interrupt();
						return;
					}
				}
			}
			Logger.Trace("InFlight/Triggered/Critical, return");
		}
		else if (this.ShouldTrigger((ISequenceItem)null, (ISequenceItem)null) && this.Parent != null)
		{
			Logger.Trace("ShouldTrigger returned true");
			if (ItemUtility.IsInRootContainer(this.Parent) && (int)((ISequenceEntity)this.Parent).Status == 1 && (int)this.Status != 5)
			{
				Target = DSOTarget.FindTarget(this.Parent);
				if (Target != null)
				{
					UpdateChildren((ISequenceContainer)Instructions);
				}
				Triggered = true;
				Logger.Info("Interrupting current Instruction Set");
				Critical = true;
				try
				{
					RunningItem = WhenPlugin.GetRunningItem();
					if (this is WhenUnsafe)
					{
						WhenUnsafe.RunningItem = RunningItem;
					}
					sequenceMediator.CancelAdvancedSequence();
					Logger.Info("Canceling sequence...");
					await Task.Delay(1000);
					while (sequenceMediator.IsAdvancedSequenceRunning())
					{
						Logger.Info("Delay 1000");
						await Task.Delay(1000);
					}
					Logger.Info("Sequence no longer running");
					CheckSlewing();
				}
				finally
				{
					Critical = false;
				}
				await sequenceMediator.StartAdvancedSequence(true);
				Logger.Info("Restarting sequence, Triggered -> true");
			}
			else if (!ItemUtility.IsInRootContainer(this.Parent))
			{
				Logger.Info("Can't run When because Parent isn't in root container, " + ((ISequenceEntity)this.Parent).Name);
			}
			else if ((int)((ISequenceEntity)this.Parent).Status != 1)
			{
				Logger.Info("Can't run When because Parent is not running, " + ((ISequenceEntity)this.Parent).Name + ": " + ((object)((ISequenceEntity)this.Parent).Status/*cast due to constrained. prefix*/).ToString());
			}
		}
		else
		{
			Logger.Trace("ShouldTrigger returned false");
		}
	}

	public override string ToString()
	{
		return "Trigger: When";
	}

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		Logger.Trace("Id = " + whenId);
		if (InFlight)
		{
			Logger.Trace("ShouldTrigger: FALSE (InFlight) ");
			return false;
		}
		if (!Check())
		{
			if (previousItem == null && nextItem == null)
			{
				Logger.Info("ShouldTrigger TRUE from InterruptWhen, setting TriggerRunner");
				return true;
			}
			Logger.Info("ShouldTrigger TRUE, setting TriggerRunner");
			this.TriggerRunner = (SequentialContainer)Instructions;
			NextItem = nextItem;
			PreviousItem = previousItem;
			return true;
		}
		Logger.Trace("ShouldTrigger: FALSE");
		return false;
	}

	public async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Logger.Info("Execute " + whenId);
		if (Critical)
		{
			Logger.Info("When: Execute in critical section; return");
			return;
		}
		if (InFlight)
		{
			Logger.Info("When: InFlight; return");
			return;
		}
		try
		{
			while (true)
			{
				InFlight = true;
				Triggered = false;
				token.ThrowIfCancellationRequested();
				Logger.Info("When: running TriggerRunner, InFlight -> true, Triggered -> false");
				CheckSlewing();
				await ((SequenceItem)this.TriggerRunner).Run(progress, token);
				token.ThrowIfCancellationRequested();
				if (this is WhenUnsafe && !Check())
				{
					((SequenceContainer)this.TriggerRunner).ResetAll();
					continue;
				}
				break;
			}
		}
		finally
		{
			InFlight = false;
			Triggered = false;
			if (this is WhenSwitch { OnceOnly: not false } whenSwitch)
			{
				Logger.Info("When: Execute done; InFlight -> false, Triggered false, DISABLED");
				whenSwitch.Disabled = true;
			}
			Logger.Info("When: Execute done; InFlight -> false, Triggered false");
		}
	}

	public InputTarget DSOProxyTarget()
	{
		return Target;
	}

	public InputTarget FindTarget(ISequenceContainer c)
	{
		while (c != null)
		{
			IDeepSkyObjectContainer val = (c as IDeepSkyObjectContainer);
			if (val != null)
			{
				return val.Target;
			}
			c = ((IDroppable)c).Parent;
		}
		return null;
	}

	public override Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return Execute(progress, token);
	}
}
