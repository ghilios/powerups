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

/// <summary>Initializes a Powerups array variable to a literal or expression-driven sequence of values.</summary>
[ExportMetadata("Name", "Initialize Array")]
[ExportMetadata("Description", "Creates or re-initializes an Array")]
[ExportMetadata("Icon", "ArraySVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class InitializeArray : SequenceItem, IValidatable
{
	public static readonly string VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

	private Expr _NameExpr;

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
	public InitializeArray()
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
		NameExpr = new Expr((ISequenceEntity)this);
	}

	public InitializeArray(InitializeArray copyMe)
		: base((SequenceItem)copyMe)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			this.Name = copyMe.Name;
			this.Icon = copyMe.Icon;
			NameExpr = new Expr((ISequenceEntity)this, copyMe.NameExpr.Expression);
		}
	}

	public override object Clone()
	{
		return new InitializeArray(this);
	}

	public override string ToString()
	{
		return "Initialize Array: " + NameExpr.StringValue;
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
		}
		Expr.AddExprIssues(list, NameExpr);
		Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (Symbol.Arrays.TryGetValue(NameExpr.StringValue, out var value))
		{
			value.Clear();
		}
		else
		{
			Symbol.Arrays.TryAdd(NameExpr.StringValue, new Symbol.Array());
		}
		return Task.CompletedTask;
	}
}
