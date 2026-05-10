using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using RelayCommand = GalaSoft.MvvmLight.Command.RelayCommand;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Loop-control instruction that breaks out of the innermost enclosing loop container.</summary>
[ExportMetadata("Name", "Breakpoint")]
[ExportMetadata("Description", "Wait indefinitely (until instruction is stopped or deleted)")]
[ExportMetadata("Icon", "HourglassSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class Break : SequenceItem
{
	private int time;

	private bool inFlight;

	private CancellationTokenSource cts;

	private RelayCommand stopInstructions;

	[JsonProperty]
	public int Time
	{
		get
		{
			return time;
		}
		set
		{
			time = value;
			this.RaisePropertyChanged("Time");
		}
	}

	[JsonProperty]
	public bool InFlight
	{
		get
		{
			return inFlight;
		}
		set
		{
			inFlight = value;
			this.RaisePropertyChanged("InFlight");
			this.RaisePropertyChanged("NotInFlight");
		}
	}

	public bool NotInFlight
	{
		get
		{
			return !InFlight;
		}
		set
		{
		}
	}

	public bool Notify { get; set; } = true;

	[JsonProperty]
	public string Reason { get; set; } = "";

	public ICommand StopInstructions
	{
		get
		{
			RelayCommand obj = stopInstructions;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand(PerformStopInstructions, false);
				RelayCommand val2 = val;
				stopInstructions = val;
				obj = val2;
			}
			return (ICommand)obj;
		}
	}

	[ImportingConstructor]
	public Break()
	{
		Time = 43200;
	}

	private Break(Break cloneMe)
		: base((SequenceItem)cloneMe)
	{
	}

	public override object Clone()
	{
		return new Break(this)
		{
			Time = Time,
			Reason = Reason
		};
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		InFlight = true;
		cts = new CancellationTokenSource();
		CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(new CancellationToken[2] { cts.Token, token });
		try
		{
			if (Notify)
			{
				if (Reason != null && Reason.Length > 0)
				{
					Notification.ShowWarning("Breakpoint: " + Reason);
				}
				else
				{
					Notification.ShowWarning("Breakpoint hit!");
				}
			}
			await CoreUtil.Wait(this.GetEstimatedDuration(), true, cancellationTokenSource.Token, progress, "");
		}
		finally
		{
			InFlight = false;
		}
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return TimeSpan.FromSeconds(60.0);
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"Break"}, Time: 12 hours";
	}

	private void PerformStopInstructions()
	{
		if (InFlight)
		{
			cts.Cancel();
		}
	}
}
