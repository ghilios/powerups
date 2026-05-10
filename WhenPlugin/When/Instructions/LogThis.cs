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

/// <summary>Adds an inline log entry to NINA's log every time the parent container runs this instruction.</summary>
[ExportMetadata("Name", "Log On Click")]
[ExportMetadata("Description", "Add your own entry into NINA's log")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class LogThis : SequenceItem
{
	private RelayCommand postInstructions;

	public string LogText { get; set; }

	public ICommand SendInstruction
	{
		get
		{
			RelayCommand obj = postInstructions;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand(AddToLog, false);
				RelayCommand val2 = val;
				postInstructions = val;
				obj = val2;
			}
			return (ICommand)obj;
		}
	}

	[ImportingConstructor]
	public LogThis()
	{
	}

	private LogThis(LogThis cloneMe)
		: base((SequenceItem)cloneMe)
	{
	}

	public override object Clone()
	{
		LogThis logThis = new LogThis();
		logThis.Name = this.Name;
		logThis.Icon = this.Icon;
		return logThis;
	}

	public void AddToLog()
	{
		Logger.Error("!!! User says: " + LogText);
		LogText = "";
		this.RaisePropertyChanged("LogText");
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return Task.CompletedTask;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: LogThis";
	}
}
