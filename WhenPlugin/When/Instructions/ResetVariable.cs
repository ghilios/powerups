using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Resets a Powerups variable to its declared initial expression.</summary>
[ExportMetadata("Name", "Set Variable")]
[ExportMetadata("Description", "If the variable has been previously defined, its value will become the result of the specified expression")]
[ExportMetadata("Icon", "VariableSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class ResetVariable : SequenceItem, IValidatable
{
	private Expr _Expr;

	private string variable;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr Expr
	{
		get
		{
			return _Expr;
		}
		set
		{
			_Expr = value;
			this.RaisePropertyChanged("Expr");
		}
	}

	[JsonProperty]
	public string Variable
	{
		get
		{
			return variable;
		}
		set
		{
			if (!(value == variable))
			{
				variable = value;
				this.RaisePropertyChanged("Variable");
			}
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

	[JsonProperty]
	public string CValueExpr
	{
		get
		{
			return null;
		}
		set
		{
			Expr.Expression = value;
			this.RaisePropertyChanged("Expr.Expression");
		}
	}

	[ImportingConstructor]
	public ResetVariable()
	{
		this.Icon = this.Icon;
		Expr = new Expr((ISequenceEntity)this);
	}

	public ResetVariable(ResetVariable copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
		}
	}

	public override object Clone()
	{
		ResetVariable resetVariable = new ResetVariable(this);
		resetVariable.Expr = new Expr((ISequenceEntity)resetVariable, Expr.Expression);
		resetVariable.Expr.Type = "Any";
		resetVariable.Variable = Variable;
		return resetVariable;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (Issues.Count != 0)
		{
			throw new SequenceEntityFailedException("The instruction is invalid");
		}
		Symbol.UpdateSwitchWeatherData();
		Expr.Evaluate();
		Symbol symbol = Symbol.FindSymbol(Variable, this.Parent);
		if (symbol == null || !(symbol is SetVariable))
		{
			throw new SequenceEntityFailedException("The symbol isn't found or isn't a Variable");
		}
		if (Expr.Error != null)
		{
			throw new SequenceEntityFailedException("The value of the expression '" + Expr.Expression + "' was invalid");
		}
		if (!(symbol is SetVariable { Executed: not false }))
		{
			throw new SequenceEntityFailedException("The Variable definition has not been executed");
		}
		string definition = symbol.Definition;
		if (Expr.StringValue != null)
		{
			symbol.Expr.Error = null;
			symbol.Definition = "'" + Expr.StringValue + "'";
		}
		else
		{
			symbol.Definition = Expr.Value.ToString();
		}
		Logger.Info("ResetVariable: " + Variable + " from " + definition + " to " + symbol.Definition);
		Symbol.SymbolDirty(symbol);
		Expr.Refresh();
		return Task.CompletedTask;
	}

	private bool IsAttachedToRoot()
	{
		for (ISequenceContainer parent = this.Parent; parent != null; parent = ((IDroppable)parent).Parent)
		{
			if (parent is SequenceRootContainer)
			{
				return true;
			}
		}
		return false;
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"ResetVariable"}, Variable: {variable}, Expr: {Expr}";
	}

	public bool Validate()
	{
		if (!IsAttachedToRoot())
		{
			return true;
		}
		List<string> list = new List<string>();
		Symbol symbol = null;
		if (Expr.Expression.Length == 0 || Variable == null || Variable.Length == 0)
		{
			list.Add("The variable and new value expression must both be specified");
		}
		else if (Variable.Length > 0 && !Regex.IsMatch(Variable, Symbol.VALID_SYMBOL))
		{
			list.Add("'" + Variable + "' is not a legal Variable name");
		}
		else
		{
			symbol = Symbol.FindSymbol(Variable, this.Parent);
			if (symbol == null)
			{
				list.Add("The Variable '" + Variable + "' is not in scope.");
			}
			else if (symbol is SetConstant)
			{
				list.Add("The symbol '" + Variable + "' is a Constant and may not be used with this instruction");
			}
		}
		if (symbol is SetVariable { Executed: false })
		{
			Expr.Evaluate();
		}
		Expr.AddExprIssues(list, Expr);
		Issues = list;
		return Issues.Count == 0;
	}
}
