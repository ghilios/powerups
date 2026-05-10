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

/// <summary>Writes a value into an indexed slot of a Powerups array variable.</summary>
[ExportMetadata("Name", "Put into Array")]
[ExportMetadata("Description", "Puts a value into an Array at the specified index")]
[ExportMetadata("Icon", "ArraySVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class PutArray : SequenceItem, IValidatable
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
	public PutArray()
	{
		this.Name = this.Name;
		this.Icon = this.Icon;
		IExpr = new Expr((ISequenceEntity)this);
		VExpr = new Expr((ISequenceEntity)this);
		NameExpr = new Expr((ISequenceEntity)this);
	}

	public PutArray(PutArray copyMe)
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
		PutArray putArray = new PutArray(this);
		putArray.IExpr = new Expr((ISequenceEntity)putArray, IExpr.Expression, "Any");
		putArray.VExpr = new Expr((ISequenceEntity)putArray, VExpr.Expression);
		putArray.NameExpr = new Expr((ISequenceEntity)putArray, NameExpr.Expression);
		return putArray;
	}

	public override string ToString()
	{
		return $"Put Array: {NameExpr.StringValue} at {IExpr.Value}, value {VExpr.Value}";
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
		Symbol.UpdateSwitchWeatherData();
		VExpr.Evaluate();
		object value2 = ((VExpr.Value == double.NegativeInfinity) ? VExpr.ValueString : ((object)VExpr.Value));
		try
		{
			value[IExpr.ValueString] = value2;
		}
		catch (Exception ex)
		{
			throw new SequenceEntityFailedException(ex.Message);
		}
		return Task.CompletedTask;
	}
}
