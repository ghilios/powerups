using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Writes a single line to NINA's log via Logger.Info; the message can include expression-evaluated values.</summary>
[ExportMetadata("Name", "Annotation +")]
[ExportMetadata("Description", "Add the specified text to the log, expanding any expressions within {}'s")]
[ExportMetadata("Icon", "ScriptSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class Log : SequenceItem, IValidatable
{
	private IList<string> issues = new List<string>();

	private string script;

	private string iProcessedScript;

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
			_ = ProcessedScript;
			this.RaisePropertyChanged("Script");
			this.RaisePropertyChanged("ProcessedScript");
			this.RaisePropertyChanged("ProcessedScriptAnnotated");
		}
	}

	public string ProcessedScriptAnnotated
	{
		get
		{
			return "Will be logged as: " + iProcessedScript;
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
				while (true)
				{
					string value = Regex.Match(text, "\\{([^\\}]+)\\}").Groups[1].Value;
					if (value.Length == 0)
					{
						break;
					}
					Expr expr = new Expr((ISequenceEntity)this, value);
					ProcessedScriptError = null;
					if (expr.Error != null)
					{
						ProcessedScriptError = expr.Error;
						return "Error";
					}
					text = text.Replace("{" + value + "}", expr.ValueString);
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

	public Log()
	{
	}

	private Log(Log cloneMe)
		: this()
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		return new Log(this)
		{
			Script = Script
		};
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		await Symbol.UpdateSwitchWeatherData();
		Logger.Warning("User log: " + ProcessedScript);
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		_ = ProcessedScript;
		if (ProcessedScriptError != null)
		{
			list.Add(ProcessedScriptError);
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
		return $"Category: {this.Category}, Item: {"Log"}, Text: {Script} ProcessedText: {ProcessedScript}";
	}
}
