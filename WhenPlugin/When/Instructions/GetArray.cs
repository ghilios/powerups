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

/// <summary>Reads an indexed value from a Powerups array variable into another variable or expression.</summary>
[ExportMetadata("Name", "Get from Array")]
[ExportMetadata("Description", "Gets a value from an Array at the specified index into a Variable")]
[ExportMetadata("Icon", "ArraySVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class GetArray : SequenceItem, IValidatable
{
	private Expr _NameExpr;

	private Expr _IExpr;

	private Expr _VExpr;

	public static readonly string VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr NameExpr
	{
		get
		{
			return _NameExpr;
		}
		set
		{
			_NameExpr = value;
			this.RaisePropertyChanged("NameExpr");
		}
	}

	[JsonProperty]
	public Expr IExpr
	{
		get
		{
			return _IExpr;
		}
		set
		{
			_IExpr = value;
			this.RaisePropertyChanged("IExpr");
		}
	}

	[JsonProperty]
	public Expr VExpr
	{
		get
		{
			return _VExpr;
		}
		set
		{
			_VExpr = value;
			this.RaisePropertyChanged("VExpr");
		}
	}

	[JsonProperty]
	public string Identifier
	{
		get
		{
			return null;
		}
		set
		{
			NameExpr.Expression = value;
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
	public GetArray()
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
		IExpr = new Expr((ISequenceEntity)this);
		VExpr = new Expr((ISequenceEntity)this);
		NameExpr = new Expr((ISequenceEntity)this);
	}

	public GetArray(GetArray copyMe)
		: base((SequenceItem)copyMe)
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
		GetArray getArray = new GetArray(this);
		getArray.IExpr = new Expr((ISequenceEntity)getArray, IExpr.Expression, "Any");
		getArray.VExpr = new Expr((ISequenceEntity)getArray, VExpr.Expression);
		getArray.NameExpr = new Expr((ISequenceEntity)getArray, NameExpr.Expression);
		return getArray;
	}

	public override string ToString()
	{
		return $"Get Array: {NameExpr.StringValue} at {IExpr.Value}, into Variable {VExpr.Expression}";
	}

	public bool Validate()
	{
		IList<string> list = new List<string>();
		if (NameExpr.StringValue != null)
		{
			if (NameExpr.StringValue.Length == 0)
			{
				list.Add("A name for the Array must be specified");
			}
			else if (!Regex.IsMatch(NameExpr.StringValue, VALID_SYMBOL))
			{
				list.Add("The name of an Array must be alphanumeric");
			}
			else if (IExpr != null && IExpr.Expression != null && IExpr.Expression.Length == 0)
			{
				list.Add("The Array index must be specified");
			}
		}
		Expr.AddExprIssues(list, IExpr, VExpr, NameExpr);
		Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (!Symbol.Arrays.TryGetValue(NameExpr.StringValue, out var value))
		{
			throw new SequenceEntityFailedException("The Array named '" + Identifier + " has not been initialized");
		}
		if (!value.TryGetValue(IExpr.ValueString, out var value2))
		{
			Logger.Warning("There is no value at index " + (int)IExpr.Value + " in Array " + Identifier + "; returning -1");
			value2 = -1;
		}
		string expression = VExpr.Expression;
		if (expression == null || expression.Length == 0)
		{
			throw new SequenceEntityFailedException("There must be a result Variable specified in order to use the Get from Array instruction");
		}
		Symbol symbol = Symbol.FindSymbol(expression, this.Parent);
		if (symbol != null && symbol is SetVariable setVariable)
		{
			if (value2 is string text)
			{
				value2 = "'" + text + "'";
			}
			setVariable.Definition = value2.ToString();
			Logger.Info("Setting Variable " + ((object)setVariable)?.ToString() + " to " + value2);
			return Task.CompletedTask;
		}
		throw new SequenceEntityFailedException("Result Variable is not defined: " + VExpr.Expression);
	}
}
