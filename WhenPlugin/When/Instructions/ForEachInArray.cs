using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Iterates an instruction set across the elements of a Powerups array variable.</summary>
[ExportMetadata("Name", "For Each in Array")]
[ExportMetadata("Description", "Iterates over the elements of an Array, executing the embedded instructions for each")]
[ExportMetadata("Icon", "ArraySVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class ForEachInArray : ForEachList, IValidatable
{
	private string indexVariable = "";

	private string valueVariable = "";

	private Expr _NameExpr;

	public static readonly string VALID_SYMBOL = "^[a-zA-Z][a-zA-Z0-9-+_]*$";

	[JsonProperty]
	public string IndexVariable
	{
		get
		{
			return indexVariable;
		}
		set
		{
			indexVariable = value;
			this.RaisePropertyChanged("IndexVariable");
		}
	}

	[JsonProperty]
	public string ValueVariable
	{
		get
		{
			return valueVariable;
		}
		set
		{
			valueVariable = value;
			this.RaisePropertyChanged("ValueVariable");
		}
	}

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
	public string Array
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

	[ImportingConstructor]
	public ForEachInArray()
	{
		NameExpr = new Expr((ISequenceEntity)this);
	}

	public ForEachInArray(ForEachInArray copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			ValueVariable = copyMe.ValueVariable;
			IndexVariable = copyMe.IndexVariable;
		}
	}

	public override object Clone()
	{
		ForEachInArray forEachInArray = new ForEachInArray(this);
		forEachInArray.Items = new ObservableCollection<ISequenceItem>(this.Items.Select(delegate(ISequenceItem i)
		{
			object obj = ((ICloneable)i).Clone();
			return (ISequenceItem)((obj is ISequenceItem) ? obj : null);
		}));
		foreach (ISequenceItem item in forEachInArray.Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)forEachInArray);
		}
		this.AttachNewParent(this.Parent);
		if (forEachInArray.Conditions.Count == 0)
		{
			forEachInArray.Add((ISequenceCondition)new LoopCondition());
		}
		forEachInArray.NameExpr = new Expr((ISequenceEntity)forEachInArray, NameExpr.Expression);
		return forEachInArray;
	}

	public new string ValidateArguments()
	{
		if (IndexVariable == null || IndexVariable.Length == 0)
		{
			return "There must be an index variable specified";
		}
		if (ValueVariable == null || ValueVariable.Length == 0)
		{
			return "There must be a value variable specified";
		}
		if (NameExpr.StringValue != null)
		{
			if (NameExpr.StringValue.Length == 0)
			{
				return "A name for the Array must be specified";
			}
			if (!Regex.IsMatch(NameExpr.StringValue, VALID_SYMBOL))
			{
				return "The name of an Array must be alphanumeric";
			}
		}
		return null;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"ForEachInArray"}, IndexVariable: {IndexVariable}, ValueVariable: {ValueVariable}, Array: {NameExpr.Expression}";
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Symbol.Array value = new Symbol.Array();
		if (NameExpr.StringValue != null)
		{
			if (NameExpr.StringValue.Length == 0)
			{
				throw new SequenceEntityFailedException("An Array must be specified and must have been initialized");
			}
			if (!Symbol.Arrays.ContainsKey(NameExpr.StringValue))
			{
				throw new SequenceEntityFailedException("The Array specified does not exist");
			}
			if (!Symbol.Arrays.TryGetValue(NameExpr.StringValue, out value))
			{
				throw new SequenceEntityFailedException("Huh?  Key exists but not Array??");
			}
		}
		ETokens = new string[value.Count];
		int num = 0;
		foreach (KeyValuePair<object, object> item in value)
		{
			ETokens[num++] = item.Key?.ToString() + "," + item.Value;
		}
		if (this.Conditions.Count > 0)
		{
			ISequenceCondition obj = this.Conditions[0];
			LoopCondition val = (obj as LoopCondition);
			if (val != null)
			{
				val.Iterations = ETokens.Length;
			}
		}
		base.Variable = IndexVariable + "," + ValueVariable;
		StringBuilder stringBuilder = new StringBuilder();
		string[] eTokens = ETokens;
		foreach (string value2 in eTokens)
		{
			stringBuilder.Append(value2);
			stringBuilder.Append(";");
		}
		base.ListExpression = stringBuilder.ToString();
		return this.Execute(progress, token);
	}

	public new bool Validate()
	{
		List<string> list = new List<string>();
		if (!IsAttachedToRoot())
		{
			return true;
		}
		string text = ValidateArguments();
		if (text != null)
		{
			list.Add(text);
		}
		Expr.AddExprIssues(list, NameExpr);
		this.Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}
}
