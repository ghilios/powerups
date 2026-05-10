using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Container that re-runs its children until every child reports success in a single pass.</summary>
[ExportMetadata("Name", "Repeat Until All Succeed")]
[ExportMetadata("Description", "Retry the included instructions until all of them have finished successfully.")]
[ExportMetadata("Icon", "LoopSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class RepeatUntilAllSucceed : IfCommand, IValidatable
{
	[JsonProperty]
	public Expr WaitExpr { get; set; }

	[ImportingConstructor]
	public RepeatUntilAllSucceed()
	{
		base.Instructions = new IfContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Instructions).Name = this.Name;
		((SequenceItem)base.Instructions).Icon = this.Icon;
		WaitExpr = new Expr((ISequenceEntity)this, "60");
	}

	private RepeatUntilAllSucceed(RepeatUntilAllSucceed cloneMe)
		: this()
	{
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceItem)cloneMe);
			base.Instructions = cloneMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = this.Name;
			((SequenceItem)base.Instructions).Icon = this.Icon;
			WaitExpr = new Expr((ISequenceEntity)this, cloneMe.WaitExpr.Expression);
		}
	}

	public override object Clone()
	{
		return new RepeatUntilAllSucceed(this);
	}

	public override void ResetProgress()
	{
		this.Status = SequenceEntityStatus.CREATED;
		((SequenceItem)base.Instructions).ResetProgress();
	}

	public override string ToString()
	{
		return "Instruction RepeatUntilAllSucceed";
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		int attempts = 1;
		while (true)
		{
			bool failed = false;
			ISequenceItem failedItem = null;
			foreach (ISequenceItem item in ((SequenceContainer)base.Instructions).Items)
			{
				if ((int)((ISequenceEntity)item).Status == 5)
				{
					continue;
				}
				try
				{
					CancellationTokenSource cts = new CancellationTokenSource();
					await item.Run(progress, token);
					if (cts.IsCancellationRequested)
					{
						cts.Dispose();
						return;
					}
					cts.Dispose();
					if ((int)((ISequenceEntity)item).Status == 3)
					{
						Logger.Info(((ISequenceEntity)item).Name + ": failed, restarting instructions...");
						failedItem = item;
						((SequenceItem)base.Instructions).ResetProgress();
						attempts++;
						failed = true;
						break;
					}
					Logger.Info(((ISequenceEntity)item).Name + ": ok");
				}
				catch (Exception ex)
				{
					Logger.Warning("Exception running instruction in RUOS: " + ex);
					failedItem = item;
					failed = true;
					attempts++;
					break;
				}
			}
			foreach (ISequenceItem item2 in ((SequenceContainer)base.Instructions).Items)
			{
				if ((int)((ISequenceEntity)item2).Status == 0)
				{
					Logger.Info(((ISequenceEntity)item2).Name + ": didn't finish, restarting instructions...");
					failedItem = item2;
					((SequenceItem)base.Instructions).ResetProgress();
					attempts++;
					failed = true;
					break;
				}
			}
			if (!failed)
			{
				break;
			}
			if (WaitExpr.Value > 0.0)
			{
				await CoreUtil.Wait(TimeSpan.FromSeconds(WaitExpr.Value), true, token, progress, ((ISequenceEntity)failedItem).Name + " instruction failed; waiting to repeat");
			}
		}
		Logger.Info("RetryUntilAllSucceed finished after " + attempts + " attempt" + ((attempts == 1) ? "." : "s."));
	}

	private string ValidateTime(double time)
	{
		if (time >= 0.0)
		{
			return string.Empty;
		}
		return "Wait time must be greater than zero!";
	}

	public override bool Validate()
	{
		CommonValidate();
		if (base.Instructions.PseudoParent == null)
		{
			base.Instructions.PseudoParent = (ISequenceEntity)this;
		}
		List<string> list = new List<string>();
		string text = ValidateTime(WaitExpr.Value);
		if (text != string.Empty)
		{
			list.Add(text);
		}
		WaitExpr.Validate();
		base.Issues = list;
		return list.Count == 0;
	}
}
