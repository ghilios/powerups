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
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Classic if/then/else container — picks between two child instruction sets based on an expression.</summary>
[ExportMetadata("Name", "If/Then/Else")]
[ExportMetadata("Description", "Executes an instruction set if the Expression is True (or 1)")]
[ExportMetadata("Icon", "IfSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class IfThenElse : IfCommand, IValidatable, ITrueFalse
{
	private Expr _IfExpr;

	[JsonProperty]
	public IfContainer ElseInstructions { get; set; }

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
	public IfThenElse()
	{
		IfExpr = new Expr((ISequenceEntity)this);
		base.Instructions = new IfContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Instructions).Name = this.Name;
		((SequenceItem)base.Instructions).Icon = this.Icon;
		ElseInstructions = new IfContainer();
		ElseInstructions.AttachNewParent(this.Parent);
		ElseInstructions.PseudoParent = (ISequenceEntity)this;
		ElseInstructions.Name = this.Name;
		ElseInstructions.Icon = this.Icon;
	}

	public IfThenElse(IfThenElse copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			IfExpr = new Expr((ISequenceEntity)this, copyMe.IfExpr.Expression);
			base.Instructions = copyMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = this.Name;
			((SequenceItem)base.Instructions).Icon = this.Icon;
			ElseInstructions = copyMe.ElseInstructions.Clone();
			ElseInstructions.AttachNewParent(this.Parent);
			ElseInstructions.PseudoParent = (ISequenceEntity)this;
			ElseInstructions.Name = this.Name;
			ElseInstructions.Icon = this.Icon;
		}
	}

	public override object Clone()
	{
		return new IfThenElse(this);
	}

	public bool Check()
	{
		return false;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Logger.Info("Execute, Predicate: " + IfExpr.Expression);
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
				Logger.Info("Predicate is true; running Then");
				await ((SequenceItem)base.Instructions).Run(progress, token);
			}
			else
			{
				Logger.Info("Predicate is false; running Else");
				await ElseInstructions.Run(progress, token);
			}
		}
		catch (ArgumentException ex)
		{
			Logger.Info("If error: " + ex.Message);
			this.Status = SequenceEntityStatus.FAILED;
		}
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"IfThenElse"}, Expr: {IfExpr}";
	}

	public override void ResetProgress()
	{
		base.ResetProgress();
		ElseInstructions.ResetAll();
		foreach (ISequenceItem item in ElseInstructions.Items)
		{
			item.ResetProgress();
		}
	}

	public override void ResetAll()
	{
		base.ResetAll();
		ElseInstructions.ResetAll();
	}

	public override void AfterParentChanged()
	{
		base.AfterParentChanged();
		foreach (ISequenceItem item in ElseInstructions.Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
	}

	public new bool Validate()
	{
		List<string> list = new List<string>();
		ValidateInstructions(base.Instructions);
		ValidateInstructions(ElseInstructions);
		Expr.AddExprIssues(list, IfExpr);
		Switches = Symbol.GetSwitches();
		this.RaisePropertyChanged("Switches");
		base.Issues = list;
		return list.Count == 0;
	}
}
