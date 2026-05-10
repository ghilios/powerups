using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Condition that becomes 'done' the first time an attached safety check returns Safe.</summary>
[ExportMetadata("Name", "Once Safe")]
[ExportMetadata("Description", "Waits for Safe condition, then executes the specified instructions.")]
[ExportMetadata("Icon", "ShieldSVG")]
[ExportMetadata("Category", "Powerups (Safety)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class OnceSafe : IfCommand, IValidatable, IDSOTargetProxy
{
	private ISafetyMonitorMediator safetyMonitorMediator;

	private bool isSafe;

	public InputTarget Target;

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

	public TimeSpan WaitInterval { get; set; } = TimeSpan.FromSeconds(5.0);

	[ImportingConstructor]
	public OnceSafe(ISafetyMonitorMediator safetyMediator)
	{
		base.Instructions = new IfContainer();
		((SequenceContainer)base.Instructions).Add((ISequenceCondition)new LoopCondition
		{
			Iterations = 1
		});
		((SequenceContainer)base.Instructions).Add((ISequenceCondition)new SafetyMonitorCondition(safetyMediator));
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		safetyMonitorMediator = safetyMediator;
	}

	public OnceSafe(OnceSafe copyMe)
		: this(copyMe.safetyMonitorMediator)
	{
		if (copyMe == null)
		{
			return;
		}
		this.CopyMetaData((SequenceItem)copyMe);
		base.Instructions = copyMe.Instructions.Clone();
		foreach (ISequenceCondition condition in ((SequenceContainer)copyMe.Instructions).Conditions)
		{
			((SequenceContainer)base.Instructions).Add((ISequenceCondition)((ICloneable)condition).Clone());
		}
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
	}

	public override object Clone()
	{
		return new OnceSafe(this);
	}

	private void UpdateChildren(ISequenceContainer c)
	{
		foreach (ISequenceItem item in c.Items)
		{
			_ = item;
			((IDroppable)c).AfterParentChanged();
		}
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
		ISequenceItem runningItem = WhenUnsafe.RunningItem;
		if (runningItem != null)
		{
			Target = DSOTarget.FindTarget(((IDroppable)runningItem).Parent);
		}
		else
		{
			Target = DSOTarget.FindTarget(this.Parent);
		}
		if (Target != null)
		{
			Logger.Info("Found Target: " + (object)Target);
			UpdateChildren((ISequenceContainer)base.Instructions);
		}
		await ((SequenceItem)base.Instructions).Run(progress, token);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: OnceSafe";
	}

	public new bool Validate()
	{
		CommonValidate();
		List<string> list = (List<string>)(base.Issues = new List<string>());
		return list.Count == 0;
	}

	public InputTarget DSOProxyTarget()
	{
		return Target;
	}

	public InputTarget FindTarget(ISequenceContainer c)
	{
		while (c != null)
		{
			if (c is IDSOTargetProxy iDSOTargetProxy)
			{
				return iDSOTargetProxy.DSOProxyTarget();
			}
			c = ((IDroppable)c).Parent;
		}
		return null;
	}
}
