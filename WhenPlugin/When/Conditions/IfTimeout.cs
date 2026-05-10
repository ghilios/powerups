using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Container that runs its 'instructions' branch if the 'condition' branch exceeds a timeout.</summary>
[ExportMetadata("Name", "If Timed Out")]
[ExportMetadata("Description", "Executes an instruction set if the predicate instruction failed.")]
[ExportMetadata("Icon", "IfSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class IfTimeout : IfCommand, IValidatable
{
	private int iTime = 10;

	public volatile bool TimedOut;

	private CancellationTokenSource cts;

	private CancellationTokenSource linkedCts;

	private IProgress<ApplicationStatus> progress;

	[JsonProperty]
	public int Time
	{
		get
		{
			return iTime;
		}
		set
		{
			iTime = value;
			this.RaisePropertyChanged("Time");
		}
	}

	public ICommand DropIntoIfCommand { get; set; }

	private ConditionWatchdog Watchdog { get; set; }

	public DateTime StartTime { get; set; }

	[ImportingConstructor]
	public IfTimeout()
	{
		base.Condition = new IfContainer();
		base.Instructions = new IfContainer();
		DropIntoIfCommand = new RelayCommand<DropIntoParameters>(DropIntoCondition, false);
	}

	public IfTimeout(IfTimeout copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			base.Condition = copyMe.Condition.Clone();
			base.Instructions = copyMe.Instructions.Clone();
			((SequenceItem)base.Condition).AttachNewParent(((SequenceItem)base.Instructions).Parent);
			Time = copyMe.Time;
		}
	}

	public override object Clone()
	{
		return new IfTimeout(this);
	}

	private Task CheckTimer()
	{
		TimeSpan timeSpan = DateTime.Now - StartTime;
		if (TimedOut)
		{
			return Task.CompletedTask;
		}
		if (timeSpan > TimeSpan.FromSeconds(Time))
		{
			TimedOut = true;
			Logger.Info("Timeout period over; interrupting...");
			cts.Cancel();
			linkedCts.Cancel();
			Notification.ShowWarning("Timed out!");
		}
		if (progress != null)
		{
			TimeSpan timeSpan2 = TimeSpan.FromSeconds(Time);
			string value = "Timeout in ~";
			string status;
			if (timeSpan2.Hours > 0)
			{
				TimeSpan timeSpan3 = timeSpan2 - timeSpan;
				status = $"{value} {timeSpan3.Hours:D2}:{timeSpan3.Minutes:D2}:{timeSpan3.Seconds:D2}";
			}
			else if (timeSpan2.Minutes > 0)
			{
				TimeSpan timeSpan4 = timeSpan2 - timeSpan;
				status = $"{value} {timeSpan4.Minutes:D2}:{timeSpan4.Seconds:D2}";
			}
			else
			{
				TimeSpan timeSpan5 = timeSpan2 - timeSpan;
				status = $"{value} {timeSpan5.Seconds} s";
			}
			progress?.Report(new ApplicationStatus
			{
				MaxProgress = 1,
				Progress = -1.0,
				Status = status,
				ProgressType = ApplicationStatus.StatusProgressType.Percent
			});
		}
		return Task.CompletedTask;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		ISequenceItem val = ((SequenceContainer)base.Condition).Items[0];
		if (val == null)
		{
			this.Status = SequenceEntityStatus.FAILED;
			return;
		}
		this.progress = new Progress<ApplicationStatus>(delegate(ApplicationStatus p)
		{
			p.Source = this.Name;
			progress?.Report(p);
		});
		ConditionWatchdog watch = new ConditionWatchdog(CheckTimer, TimeSpan.FromSeconds(5.0));
		watch.Start();
		cts = new CancellationTokenSource();
		linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, token);
		try
		{
			StartTime = DateTime.Now;
			TimedOut = false;
			((ISequenceEntity)val).Status = SequenceEntityStatus.CREATED;
			await val.Run(progress, linkedCts.Token);
		}
		catch (Exception ex)
		{
			watch.Cancel();
			if (TimedOut)
			{
				Logger.Info("Timed out; executing instructions...");
				await ((SequenceItem)base.Instructions).Run(progress, token);
			}
			else
			{
				Logger.Info("Exception: " + ex.Message);
			}
		}
		finally
		{
			this.progress.Report(new ApplicationStatus
			{
				ProgressType = ApplicationStatus.StatusProgressType.ValueOfMaxValue,
				Status = ""
			});
			Logger.Info("Execution terminated");
			watch.Cancel();
			cts.Dispose();
			linkedCts.Dispose();
		}
	}

	public void DropIntoCondition(DropIntoParameters parameters)
	{
		lock (IfCommand.lockObj)
		{
			IDroppable source = parameters.Source;
			TemplatedSequenceContainer val = (source as TemplatedSequenceContainer);
			ISequenceEntity val2;
			if (val != null)
			{
				val2 = (ISequenceEntity)val.Clone();
			}
			else
			{
				IDroppable source2 = parameters.Source;
				val2 = (source2 as ISequenceEntity);
			}
			ISequenceItem val3 = (val2 as ISequenceItem);
			if (val3 == null)
			{
				return;
			}
			if ((object)((IDroppable)val3).Parent != base.Condition)
			{
				ISequenceContainer parent = ((IDroppable)val3).Parent;
				if (parent != null)
				{
					parent.Remove(val3);
				}
				((IDroppable)val3).AttachNewParent((ISequenceContainer)base.Condition);
			}
			((SequenceContainer)base.Condition).Items.Clear();
			((SequenceContainer)base.Condition).Items.Add(val3);
		}
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: IfTimeout";
	}
}
