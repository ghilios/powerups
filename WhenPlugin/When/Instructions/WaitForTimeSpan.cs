using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Waits for a TimeSpan computed by an expression before continuing.</summary>
[ExportMetadata("Name", "Wait for Time Span +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Utility_WaitForTimeSpan_Description")]
[ExportMetadata("Icon", "HourglassSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class WaitForTimeSpan : SequenceItem, IValidatable
{
	private Expr _WaitExpr;

	[JsonProperty]
	public int Time
	{
		get
		{
			return 0;
		}
		set
		{
			if (WaitExpr == null)
			{
				WaitExpr = new Expr((ISequenceEntity)this, "");
			}
			WaitExpr.Expression = value.ToString();
		}
	}

	[JsonProperty]
	public Expr WaitExpr
	{
		get
		{
			return _WaitExpr;
		}
		set
		{
			_WaitExpr = value;
			this.RaisePropertyChanged("WaitExpr");
		}
	}

	public IList<string> Issues { get; set; }

	[ImportingConstructor]
	public WaitForTimeSpan()
	{
		WaitExpr = new Expr((ISequenceEntity)this, "");
	}

	private WaitForTimeSpan(WaitForTimeSpan cloneMe)
		: base((SequenceItem)cloneMe)
	{
		WaitExpr = new Expr((ISequenceEntity)this, cloneMe.WaitExpr.Expression);
		WaitExpr.Setter = ValidateTime;
		WaitExpr.Default = 1.0;
	}

	public override object Clone()
	{
		return new WaitForTimeSpan(this);
	}

	public void ValidateTime(Expr expr)
	{
		if (expr.Value < 0.0)
		{
			expr.Error = "Must be greater than or equal to zero";
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Symbol.UpdateSwitchWeatherData();
		WaitExpr.Evaluate();
		if (WaitExpr.Value == 0.0)
		{
			return Task.CompletedTask;
		}
		return CoreUtil.Wait(this.GetEstimatedDuration(), true, token, progress, "");
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		Validate();
	}

	public bool Validate()
	{
		IList<string> list = new List<string>();
		if (WaitExpr != null && WaitExpr.Error != null)
		{
			list.Add(WaitExpr.Error);
		}
		else if (WaitExpr.Value < 0.0)
		{
			list.Add("Wait time must be greater than zero");
		}
		Expr.AddExprIssues(list, WaitExpr);
		Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return TimeSpan.FromSeconds(WaitExpr.Value);
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"WaitForTimeSpan"}, Time: {WaitExpr.ValueString}s";
	}
}
