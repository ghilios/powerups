using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Defines or updates a global constant available to all subsequent expression evaluation.</summary>
[ExportMetadata("Name", "Constant")]
[ExportMetadata("Description", "Creates a Constant whose numeric value can be used in various instructions")]
[ExportMetadata("Icon", "ConstantSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SetConstant : Symbol, IValidatable
{
	private string globalName;

	private string globalValue;

	public string Dummy;

	private bool allProfiles = true;

	public string GlobalName
	{
		get
		{
			return globalName;
		}
		set
		{
			globalName = value;
		}
	}

	public string GlobalValue
	{
		get
		{
			return globalValue;
		}
		set
		{
			globalValue = value;
		}
	}

	public string GlobalAll { get; set; }

	public bool AllProfiles
	{
		get
		{
			return allProfiles;
		}
		set
		{
			if (GlobalName != null)
			{
				((object)Symbol.WhenPluginObject).GetType().GetProperty(GlobalAll)?.SetValue(Symbol.WhenPluginObject, value, null);
			}
			allProfiles = value;
		}
	}

	[JsonProperty]
	public string Constant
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
	public string CValueExpr
	{
		get
		{
			return null;
		}
		set
		{
			if (value != null)
			{
				base.Definition = value;
			}
		}
	}

	[ImportingConstructor]
	public SetConstant()
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
	}

	public SetConstant(SetConstant copyMe)
		: base(copyMe)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			this.Name = copyMe.Name;
			this.Icon = copyMe.Icon;
		}
	}

	public override object Clone()
	{
		return new SetConstant(this)
		{
			Identifier = base.Identifier,
			Definition = base.Definition,
			Expr = base.Expr
		};
	}

	public override string ToString()
	{
		if (base.Expr != null)
		{
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(41, 4);
			defaultInterpolatedStringHandler.AppendLiteral("Constant: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Identifier);
			defaultInterpolatedStringHandler.AppendLiteral(", Definition: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Definition);
			defaultInterpolatedStringHandler.AppendLiteral(", Parent ");
			ISequenceContainer parent = this.Parent;
			defaultInterpolatedStringHandler.AppendFormatted((parent != null) ? ((ISequenceEntity)parent).Name : null);
			defaultInterpolatedStringHandler.AppendLiteral(" Dirty: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Expr.Dirty);
			return defaultInterpolatedStringHandler.ToStringAndClear();
		}
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(44, 3);
		defaultInterpolatedStringHandler2.AppendLiteral("Constant: ");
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
		if (base.Identifier.Length == 0 || base.Definition.Length == 0)
		{
			list.Add("A name and a value must be specified");
		}
		else if (!Regex.IsMatch(base.Identifier, Symbol.VALID_SYMBOL))
		{
			list.Add("The name of a Constant must be alphanumeric");
		}
		else if (base.IsDuplicate)
		{
			list.Add("The Constant is already defined here; this definition will be ignored.");
		}
		Expr.AddExprIssues(list, base.Expr);
		foreach (KeyValuePair<string, Symbol> item in base.Expr.Resolved)
		{
			if (item.Value == null || item.Value is SetVariable)
			{
				list.Add("Constant definitions may not include Variables");
				break;
			}
		}
		base.Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		return Task.CompletedTask;
	}

	public void SetGlobalName(string name)
	{
		((object)Symbol.WhenPluginObject).GetType().GetProperty(GlobalName)?.SetValue(Symbol.WhenPluginObject, name, null);
	}

	public void SetGlobalValue(string expr)
	{
		((object)Symbol.WhenPluginObject).GetType().GetProperty(GlobalValue)?.SetValue(Symbol.WhenPluginObject, expr, null);
	}
}
