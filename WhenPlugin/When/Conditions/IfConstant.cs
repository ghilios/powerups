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

/// <summary>Container that runs its child instructions when a Powerups constant evaluates to true.</summary>
[ExportMetadata("Name", "If")]
[ExportMetadata("Description", "Executes an instruction set if the Expression is True (or 1)")]
[ExportMetadata("Icon", "IfSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class IfConstant : IfCommand, IValidatable, ITrueFalse
{
	private Expr _IfExpr;

	[JsonProperty]
	public string Predicate
	{
		get
		{
			return null;
		}
		set
		{
			IfExpr.Expression = value;
			this.RaisePropertyChanged("IfExpr");
		}
	}

	[JsonProperty]
	public Expr IfExpr
	{
		get
		{
			return _IfExpr;
		}
		set
		{
			_IfExpr = value;
			this.RaisePropertyChanged("IfExpr");
		}
	}

	public IList<string> Switches { get; set; }

	[ImportingConstructor]
	public IfConstant()
	{
		IfExpr = new Expr((ISequenceEntity)this);
		base.Instructions = new IfContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Instructions).Name = this.Name;
		((SequenceItem)base.Instructions).Icon = this.Icon;
	}

	public IfConstant(IfConstant copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			IfExpr = new Expr((ISequenceEntity)this, copyMe.IfExpr.Expression);
			base.Instructions = copyMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = copyMe.Name;
			((SequenceItem)base.Instructions).Icon = copyMe.Icon;
		}
	}

	public override object Clone()
	{
		return new IfConstant(this);
	}

	public bool Check()
	{
		return false;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Logger.Info("Predicate: " + IfExpr.Expression);
		if (string.IsNullOrEmpty(IfExpr.Expression))
		{
			this.Status = SequenceEntityStatus.FAILED;
			return;
		}
		try
		{
			await Symbol.UpdateSwitchWeatherData();
			if (IfExpr.ImageVolatile)
			{
				Logger.Info("ImageVolatile");
				while (TakeExposure.LastImageProcessTime < TakeExposure.LastExposureTIme)
				{
					Logger.Info("Waiting 250ms for processing...");
					progress?.Report(new ApplicationStatus
					{
						Status = ""
					});
					await CoreUtil.Wait(TimeSpan.FromMilliseconds(250.0), token, (IProgress<ApplicationStatus>)null, "");
				}
				Logger.Info("ImageVolatile, new data");
			}
			IfExpr.Evaluate();
			if (!string.Equals(IfExpr.ValueString, "0", StringComparison.OrdinalIgnoreCase) && IfExpr.Error == null)
			{
				Logger.Info("Predicate is true, " + (object)IfExpr);
				await ((SequenceItem)base.Instructions).Run(progress, token);
			}
			else
			{
				Logger.Info("Predicate is false, " + (object)IfExpr);
			}
		}
		catch (ArgumentException ex)
		{
			Logger.Info("If error: " + ex.Message);
			this.Status = SequenceEntityStatus.FAILED;
		}
	}

	public override void ResetProgress()
	{
		base.ResetProgress();
		foreach (ISequenceItem item in ((SequenceContainer)base.Instructions).Items)
		{
			item.ResetProgress();
		}
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"IfConstant"}, Expr: {IfExpr}";
	}

	public override void AfterParentChanged()
	{
		base.AfterParentChanged();
		IfExpr.Evaluate();
	}

	public new bool Validate()
	{
		CommonValidate();
		List<string> list = new List<string>();
		Switches = Symbol.GetSwitches();
		this.RaisePropertyChanged("Switches");
		Expr.AddExprIssues(list, IfExpr);
		base.Issues = list;
		return list.Count == 0;
	}
}
