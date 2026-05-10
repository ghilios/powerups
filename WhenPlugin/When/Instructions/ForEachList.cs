using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using NINA.Core.Utility;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Iterates an instruction set across the elements of a comma-separated list literal.</summary>
[ExportMetadata("Name", "For Each")]
[ExportMetadata("Description", "Iterates over a list of Variables and Expressions, executing the embedded instructions for each")]
[ExportMetadata("Icon", "ArraySVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class ForEachList : SequentialContainer, IValidatable
{
	private string variable = "";

	private string listExpression = "";

	public string[] ETokens;

	public string[] VTokens;

	[JsonProperty]
	public IfContainer Instructions { get; protected set; }

	[JsonProperty]
	public string Variable
	{
		get
		{
			return variable;
		}
		set
		{
			_ = this.Parent;
			variable = value;
			this.RaisePropertyChanged("Variable");
		}
	}

	[JsonProperty]
	public string ListExpression
	{
		get
		{
			return listExpression;
		}
		set
		{
			_ = this.Parent;
			listExpression = value;
			this.RaisePropertyChanged("ListExpression");
		}
	}

	public IList<string> Switches { get; set; }

	[ImportingConstructor]
	public ForEachList()
	{
		AssignVariables assignVariables = new AssignVariables();
		assignVariables.Name = "Assign Variables";
		this.Add((ISequenceItem)assignVariables);
	}

	public ForEachList(ForEachList copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			Variable = copyMe.Variable;
			ListExpression = copyMe.ListExpression;
		}
	}

	[OnSerializing]
	public void OnSerializing(StreamingContext context)
	{
		ISequenceItem val = null;
		foreach (ISequenceItem item in this.Items)
		{
			if (item is AssignVariables)
			{
				val = item;
			}
		}
		if (val != null)
		{
			this.Items.Remove(val);
		}
		this.Conditions.Clear();
	}

	[OnSerialized]
	public void OnSerialized(StreamingContext context)
	{
		OnDeserialized(context);
		if (this.Conditions.Count == 0)
		{
			this.Add((ISequenceCondition)new LoopCondition());
		}
	}

	[OnDeserialized]
	public void OnDeserialized(StreamingContext context)
	{
		if (this.Items.Count == 0 || !(this.Items[0] is AssignVariables))
		{
			AssignVariables assignVariables = new AssignVariables();
			assignVariables.Name = "Assign Variables";
			AssignVariables assignVariables2 = assignVariables;
			this.Items.Insert(0, (ISequenceItem)assignVariables2);
			assignVariables2.AttachNewParent((ISequenceContainer)this);
			Logger.Warning("AssignVariables wasn't found in ForEach, adding...");
		}
	}

	public override Task Interrupt()
	{
		ISequenceContainer parent = this.Parent;
		if (parent == null)
		{
			return null;
		}
		return parent.Interrupt();
	}

	public override object Clone()
	{
		ForEachList forEachList = new ForEachList(this);
		forEachList.Items = new ObservableCollection<ISequenceItem>(this.Items.Select(delegate(ISequenceItem i)
		{
			object obj = ((ICloneable)i).Clone();
			return (ISequenceItem)((obj is ISequenceItem) ? obj : null);
		}));
		foreach (ISequenceItem item in forEachList.Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)forEachList);
		}
		this.AttachNewParent(this.Parent);
		if (forEachList.Conditions.Count == 0)
		{
			forEachList.Add((ISequenceCondition)new LoopCondition());
		}
		return forEachList;
	}

	public string ValidateArguments()
	{
		ETokens = ListExpression.Split(";", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		VTokens = Variable.Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (ETokens.Length == 0 || VTokens.Length == 0)
		{
			return "There must be at least one Variable and List Expression";
		}
		string[] eTokens = ETokens;
		for (int i = 0; i < eTokens.Length; i++)
		{
			if (eTokens[i].Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length != VTokens.Length)
			{
				return "Each group in the Expression list must have " + VTokens.Length + " items; one for each Variable";
			}
		}
		return null;
	}

	public override void ResetProgress()
	{
		this.ResetProgress();
		ISequenceCondition obj = this.Conditions[0];
		((LoopCondition)((obj is LoopCondition) ? obj : null)).CompletedIterations = 0;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"ForEachList"}, Variable: {Variable}, List Expression: {ListExpression}";
	}

	protected bool IsAttachedToRoot()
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

	public bool Validate()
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
		else if (this.Conditions.Count > 0)
		{
			ISequenceCondition obj = this.Conditions[0];
			LoopCondition val = (obj as LoopCondition);
			if (val != null)
			{
				val.Iterations = ETokens.Length;
			}
		}
		foreach (ISequenceItem item in this.Items)
		{
			IValidatable val2 = (item as IValidatable);
			if (val2 != null)
			{
				val2.Validate();
			}
		}
		Switches = Symbol.GetSwitches();
		this.RaisePropertyChanged("Switches");
		this.Issues = list;
		this.RaisePropertyChanged("Issues");
		return list.Count == 0;
	}
}
