using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using Microsoft.Win32;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Runs an arbitrary external script or executable, optionally awaiting completion and capturing exit code.</summary>
[ExportMetadata("Name", "External Script +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Utility_ExternalScript_Description")]
[ExportMetadata("Icon", "ScriptSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class ExternalScript : SequenceItem, IValidatable
{
	private IList<string> issues = new List<string>();

	private string script;

	private string iProcessedScript;

	public ICommand OpenDialogCommand { get; private set; }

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

	[JsonProperty]
	public string Script
	{
		get
		{
			return script;
		}
		set
		{
			script = value;
			this.RaisePropertyChanged("Script");
			this.RaisePropertyChanged("ProcessedScript");
			this.RaisePropertyChanged("ProcessedScriptAnnotated");
		}
	}

	public string ProcessedScriptAnnotated
	{
		get
		{
			return "As processed: " + iProcessedScript;
		}
		set
		{
		}
	}

	public string ProcessedScript
	{
		get
		{
			string text = Script;
			this.RaisePropertyChanged("ProcessedScript");
			if (text != null)
			{
				ProcessedScriptError = null;
				while (true)
				{
					string value = Regex.Match(text, "\\{([^\\}]+)\\}").Groups[1].Value;
					if (value.Length == 0)
					{
						break;
					}
					Expr expr = new Expr((ISequenceEntity)this, value, "Any");
					if (expr.Error != null)
					{
						ProcessedScriptError = expr.Error;
						return "Error";
					}
					text = ((expr.StringValue == null) ? text.Replace("{" + value + "}", expr.ValueString) : text.Replace("{" + value + "}", expr.StringValue));
					if (!Symbol.IsAttachedToRoot((ISequenceEntity)this))
					{
					}
				}
			}
			iProcessedScript = text;
			this.RaisePropertyChanged("ProcessedScriptAnnotated");
			return text;
		}
		set
		{
		}
	}

	public string ProcessedScriptError { get; set; }

	public ExternalScript()
	{
		OpenDialogCommand = new RelayCommand<object>((Action<object>)delegate
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Title = Loc.Instance["Lbl_SequenceItem_Utility_ExternalScript_Name"],
				FileName = "",
				DefaultExt = ".*",
				Filter = "Any executable command |*.*"
			};
			if (openFileDialog.ShowDialog() == true)
			{
				Script = "\"" + openFileDialog.FileName + "\"";
			}
		}, false);
	}

	private ExternalScript(ExternalScript cloneMe)
		: this()
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		return new ExternalScript(this)
		{
			Script = Script
		};
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		await Symbol.UpdateSwitchWeatherData();
		Logger.Info("External Script +, script = " + Script + ", processed script = " + ProcessedScript);
		string processedScript = ProcessedScript;
		int num = await new ExternalCommandExecutor(progress).RunSequenceCompleteCommandTask(processedScript, token);
		if (num == int.MinValue)
		{
			throw new SequenceEntityFailedException("External script was unable to run successfully");
		}
		Symbol.LastExitCode = num;
		Logger.Info("External Script +, exit code = " + num);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		string processedScript = ProcessedScript;
		if (ProcessedScriptError != null)
		{
			list.Add(ProcessedScriptError);
		}
		else if (!string.IsNullOrWhiteSpace(processedScript) && !ExternalCommandExecutor.CommandExists(processedScript))
		{
			list.Add(string.Format("External Command Not Found", ExternalCommandExecutor.GetComandFromString(processedScript)));
		}
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"ExternalScript"}, Script: {Script} ProcessedScript: {ProcessedScript}";
	}
}
