using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Returns from the current Call (template execution) immediately.</summary>
[ExportMetadata("Name", "Return")]
[ExportMetadata("Description", "Return a value from a Function")]
[ExportMetadata("Icon", "MoveFocuserRelativeSVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class Return : SequenceItem, IValidatable
{
	private IFocuserMediator focuserMediator;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr RExpr { get; set; }

	[JsonProperty]
	public string RelativePositionExpr
	{
		get
		{
			return null;
		}
		set
		{
			RExpr.Expression = value;
		}
	}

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

	[ImportingConstructor]
	public Return(IFocuserMediator focuserMediator)
	{
		this.focuserMediator = focuserMediator;
		RExpr = new Expr((ISequenceEntity)this);
	}

	private Return(Return cloneMe)
		: this(cloneMe.focuserMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
		RExpr = new Expr((ISequenceEntity)this, cloneMe.RExpr.Expression, "Integer");
		RExpr.Default = 0.0;
	}

	public override object Clone()
	{
		return new Return(this);
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		Validate();
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		for (ISequenceContainer parent = this.Parent; parent != null; parent = ((IDroppable)parent).Parent)
		{
			if (parent is TemplateContainer { PseudoParent: Call pseudoParent } templateContainer)
			{
				parent.Interrupt();
				((ISequenceEntity)parent).Status = SequenceEntityStatus.FINISHED;
				foreach (ISequenceItem item in parent.Items)
				{
					_ = item;
					((ISequenceEntity)parent).Status = SequenceEntityStatus.FINISHED;
				}
				string expression = pseudoParent.ResultExpr.Expression;
				if (expression == null || expression.Length == 0)
				{
					return Task.CompletedTask;
				}
				Symbol symbol = Symbol.FindSymbol(expression, (ISequenceContainer)templateContainer);
				if (symbol != null && symbol is SetVariable setVariable)
				{
					RExpr.Evaluate();
					Logger.Warning("Call " + ((ISequenceEntity)templateContainer.Items[0]).Name + " with Arg1 = " + pseudoParent.Arg1Expr.ValueString + " is returning: " + RExpr.ValueString);
					setVariable.Definition = RExpr.Value.ToString();
					pseudoParent.ResultExpr.Evaluate();
					return Task.CompletedTask;
				}
				throw new SequenceEntityFailedException("Result Variable is not defined");
			}
		}
		throw new SequenceEntityFailedException("Return is not within a Call instruction");
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		RExpr.Validate();
		Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"Return"}, Result: {RExpr.Value}";
	}
}
