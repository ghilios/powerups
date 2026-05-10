using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using RelayCommand = GalaSoft.MvvmLight.Command.RelayCommand;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Pauses indefinitely until manually resumed via the Powerups dock panel.</summary>
[ExportMetadata("Name", "Wait Indefinitely")]
[ExportMetadata("Description", "Wait indefinitely (until instruction is stopped or deleted)")]
[ExportMetadata("Icon", "HourglassSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class WaitIndefinitely : SequenceItem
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
		}
	}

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
	public WaitIndefinitely()
	{
		Time = 43200;
	}

	private WaitIndefinitely(WaitIndefinitely cloneMe)
		: base((SequenceItem)cloneMe)
	{
	}

	public override object Clone()
	{
		return new WaitIndefinitely(this)
		{
			Time = Time
		};
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		InFlight = true;
		try
		{
			cts = new CancellationTokenSource();
			CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cts.Token, token);
			await CoreUtil.Wait(TimeSpan.FromHours(12.0), true, cancellationTokenSource.Token, progress, "");
		}
		finally
		{
			InFlight = false;
			if (cts != null)
			{
				cts.Cancel();
			}
			if (this.Parent is IfContainer { PseudoParent: InterruptTrigger pseudoParent })
			{
				pseudoParent.Validate();
			}
		}
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return TimeSpan.FromSeconds(5.0);
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"WaitIndefinitely"}, Time: 12 hours";
	}

	private void PerformStopInstructions()
	{
		if (InFlight)
		{
			cts.Cancel();
		}
	}
}
