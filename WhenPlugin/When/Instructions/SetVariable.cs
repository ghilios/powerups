using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Defines or updates a container-scoped variable, optionally typed.</summary>
[ExportMetadata("Name", "Variable")]
[ExportMetadata("Description", "Creates a Variable whose numeric value can be used in various instructions")]
[ExportMetadata("Icon", "VariableSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SetVariable : Symbol
{
	private bool iExecuted;

	private Expr _originalExpr;

	public bool Executed
	{
		get
		{
			return iExecuted;
		}
		set
		{
			iExecuted = value;
			this.RaisePropertyChanged("Executed");
		}
	}

	[JsonProperty]
	public string OriginalDefinition
	{
		get
		{
			return OriginalExpr?.Expression;
		}
		set
		{
			OriginalExpr.Expression = value;
			this.RaisePropertyChanged("OriginalExpr");
		}
	}

	public Expr OriginalExpr
	{
		get
		{
			return _originalExpr;
		}
		set
		{
			_originalExpr = value;
			this.RaisePropertyChanged("OriginalExpr");
		}
	}

	[JsonProperty]
	public string Variable
	{
		get
		{
			return null;
		}
		set
		{
			if (value != null)
			{
				base.Identifier = value;
			}
		}
	}

	[JsonProperty]
	public string OValueExpr
	{
		get
		{
			return null;
		}
		set
		{
			if (value != null)
			{
				OriginalDefinition = value;
			}
		}
	}

	public string CValue { get; set; }

	public string CValueExpr { get; set; }

	[ImportingConstructor]
	public SetVariable()
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
		OriginalExpr = new Expr((ISequenceEntity)this);
	}

	public SetVariable(SetVariable copyMe)
		: base(copyMe)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			this.Name = copyMe.Name;
			this.Icon = copyMe.Icon;
		}
	}

	[OnDeserialized]
	public void OnDeserialized(StreamingContext c)
	{
		if (base.Definition != null)
		{
			base.Definition = "";
		}
	}

	public SetVariable(string id, string def, ISequenceContainer parent)
	{
		SetVariable setVariable = new SetVariable();
		setVariable.AttachNewParent(parent);
		setVariable.Identifier = id;
		setVariable.Definition = def;
		setVariable.Executed = true;
	}

	public static void SetVariableReference(string id, string def, ISequenceContainer parent)
	{
		SetVariable setVariable = new SetVariable();
		setVariable.AttachNewParent(parent);
		setVariable.Identifier = id;
		if (def.StartsWith('@'))
		{
			setVariable.Definition = "'" + def.Substring(1) + "'";
			setVariable.Executed = true;
			return;
		}
		setVariable.Definition = def;
		setVariable.Executed = true;
		Symbol symbol = Symbol.FindSymbol(def.Substring(1), parent);
		if (symbol != null)
		{
			setVariable.Expr = symbol.Expr;
			setVariable.IsReference = true;
			return;
		}
		throw new SequenceEntityFailedException("Call by reference symbol not found: " + def);
	}

	public override object Clone()
	{
		return new SetVariable(this)
		{
			Identifier = base.Identifier,
			Definition = base.Definition,
			OriginalExpr = new Expr(OriginalExpr)
		};
	}

	public override void AfterParentChanged()
	{
		base.AfterParentChanged();
		OriginalExpr = new Expr(OriginalDefinition, this);
		OriginalExpr.Type = "Any";
		if (!Executed && this.Parent != null && base.Expr != null)
		{
			base.Expr.IsExpression = true;
			if (base.Expr.Expression.Length > 0)
			{
				base.Expr.Error = "Not evaluated";
			}
		}
	}

	public override string ToString()
	{
		if (base.Expr != null)
		{
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(41, 4);
			defaultInterpolatedStringHandler.AppendLiteral("Variable: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Identifier);
			defaultInterpolatedStringHandler.AppendLiteral(", Definition: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Definition);
			defaultInterpolatedStringHandler.AppendLiteral(", Parent ");
			ISequenceContainer parent = this.Parent;
			defaultInterpolatedStringHandler.AppendFormatted((parent != null) ? ((ISequenceEntity)parent).Name : null);
			defaultInterpolatedStringHandler.AppendLiteral(", Expr: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Expr);
			return defaultInterpolatedStringHandler.ToStringAndClear();
		}
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(44, 3);
		defaultInterpolatedStringHandler2.AppendLiteral("Variable: ");
		defaultInterpolatedStringHandler2.AppendFormatted(base.Identifier);
		defaultInterpolatedStringHandler2.AppendLiteral(", Definition: ");
		defaultInterpolatedStringHandler2.AppendFormatted(base.Definition);
		defaultInterpolatedStringHandler2.AppendLiteral(", Parent ");
		ISequenceContainer parent2 = this.Parent;
		defaultInterpolatedStringHandler2.AppendFormatted((parent2 != null) ? ((ISequenceEntity)parent2).Name : null);
		defaultInterpolatedStringHandler2.AppendLiteral(" Expr: null");
		return defaultInterpolatedStringHandler2.ToStringAndClear();
	}

	public override bool Validate()
	{
		if (!IsAttachedToRoot())
		{
			return true;
		}
		IList<string> list = new List<string>();
		if (base.Identifier.Length != 0)
		{
			string originalDefinition = OriginalDefinition;
			if (originalDefinition == null || originalDefinition.Length != 0)
			{
				if (!Regex.IsMatch(base.Identifier, Symbol.VALID_SYMBOL))
				{
					list.Add("The name of a Constant must be alphanumeric");
				}
				goto IL_005e;
			}
		}
		list.Add("A name and an initial value must be specified");
		goto IL_005e;
		IL_005e:
		if (!Executed)
		{
			OriginalExpr.Validate();
			if (OriginalExpr.Error != null)
			{
				Expr.AddExprIssues(list, OriginalExpr);
			}
		}
		if (base.Expr != null && base.Expr.Error != null)
		{
			Expr.AddExprIssues(list, base.Expr, OriginalExpr);
		}
		if (base.Expr != null && base.Definition != base.Expr.Expression)
		{
			base.Definition = base.Expr.Expression;
			Logger.Info("Validate: Definition diverges from Expr; fixing");
		}
		base.Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override void ResetProgress()
	{
		this.ResetProgress();
		Executed = false;
		base.Definition = "";
		if (base.Expr != null)
		{
			base.Expr.IsExpression = true;
			base.Expr.Evaluate();
		}
		Symbol.SymbolDirty(this);
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (Symbol.Debugging)
		{
			Logger.Info("Executing Vx");
			Symbol.DumpSymbols();
		}
		base.Expr.Type = "Any";
		base.Definition = OriginalDefinition;
		Executed = true;
		base.Expr.Evaluate();
		if (this is SetGlobalVariable && Symbol.FindGlobalSymbol(base.Identifier) is SetGlobalVariable setGlobalVariable)
		{
			foreach (KeyValuePair<string, Symbol> item in base.Expr.Resolved)
			{
				if (item.Value == null)
				{
					base.Expr.GlobalVolatile = true;
					break;
				}
			}
			setGlobalVariable.Expr = base.Expr;
			setGlobalVariable.Definition = base.Expr.Expression;
			setGlobalVariable.Executed = true;
		}
		return Task.CompletedTask;
	}
}
