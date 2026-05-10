using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;

namespace WhenPlugin.When;

/// <summary>Waits until the safety monitor reports Safe.</summary>
[ExportMetadata("Name", "Wait Until Safe +")]
[ExportMetadata("Description", "Waits until the Safety Monitor reports safe; delete this instruction to end the current sequence.")]
[ExportMetadata("Icon", "ShieldSVG")]
[ExportMetadata("Category", "Powerups (Safety)")]
[Export(typeof(ISequenceItem))]
public class WaitUntilSafe : SequenceItem, IValidatable
{
	private ISafetyMonitorMediator safetyMonitorMediator;

	protected ISequenceMediator sequenceMediator;

	private IProfileService profileService;

	private bool isSafe;

	private IList<string> issues = new List<string>();

	public bool IsSafe
	{
		get
		{
			return isSafe;
		}
		private set
		{
			isSafe = value;
			this.RaisePropertyChanged("IsSafe");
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

	public TimeSpan WaitInterval { get; set; } = TimeSpan.FromSeconds(5.0);

	[ImportingConstructor]
	public WaitUntilSafe(ISafetyMonitorMediator safetyMonitorMediator, ISequenceMediator seqMediator, IProfileService pService)
	{
		this.safetyMonitorMediator = safetyMonitorMediator;
		sequenceMediator = seqMediator;
		profileService = pService;
	}

	private WaitUntilSafe(WaitUntilSafe cloneMe)
		: this(cloneMe.safetyMonitorMediator, cloneMe.sequenceMediator, cloneMe.profileService)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		return new WaitUntilSafe(this);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (!((DeviceInfo)((IDeviceMediator<ISafetyMonitorVM, ISafetyMonitorConsumer, SafetyMonitorInfo>)(object)safetyMonitorMediator).GetInfo()).Connected && Symbol.FindSymbol("SAFE", this.Parent) == null)
		{
			list.Add(Loc.Instance["Safety Monitor not connected and SAFE not defined"]);
		}
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: WaitUntilSafe";
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		bool flag = WhenUnsafe.CheckSafe((ISequenceEntity)this, safetyMonitorMediator);
		while (!flag && this.Parent != null)
		{
			progress?.Report(new ApplicationStatus
			{
				Status = Loc.Instance["Lbl_SequenceItem_SafetyMonitor_WaitUntilSafe_Waiting"]
			});
			await CoreUtil.Wait(WaitInterval, token, (IProgress<ApplicationStatus>)null, "");
			flag = WhenUnsafe.CheckSafe((ISequenceEntity)this, safetyMonitorMediator);
		}
	}
}
