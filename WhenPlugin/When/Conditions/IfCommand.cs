using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Container.ExecutionStrategy;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Container that executes its child instruction set when a sibling instruction emits a 'matched' command.</summary>
public abstract class IfCommand : SequenceItem, ISequenceContainer, ISequenceItem, ISequenceEntity, ICloneable, IDroppable, ISequenceHasChanged, IValidatable
{
	public IList<string> issues = new List<string>();

	public static object lockObj = new object();

	[JsonProperty]
	public IfContainer Condition { get; protected set; }

	[JsonProperty]
	public IfContainer Instructions { get; protected set; }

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

	public IList<ISequenceItem> Items => ((ISequenceContainer)Instructions).Items;

	public bool IsExpanded
	{
		get
		{
			return ((ISequenceContainer)Instructions).IsExpanded;
		}
		set
		{
			((ISequenceContainer)Instructions).IsExpanded = value;
		}
	}

	public int Iterations
	{
		get
		{
			return ((ISequenceContainer)Instructions).Iterations;
		}
		set
		{
			((ISequenceContainer)Instructions).Iterations = value;
		}
	}

	public IExecutionStrategy Strategy => ((ISequenceContainer)Instructions).Strategy;

	public bool HasSpecialChars(string str)
	{
		return str.Any((char ch) => !char.IsLetterOrDigit(ch));
	}

	public string RemoveSpecialCharacters(string str)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (char c in str)
		{
			if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '.' || c == '_')
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public override void ResetProgress()
	{
		this.ResetProgress();
		Instructions.ResetAll();
		foreach (ISequenceItem item in Instructions.Items)
		{
			item.ResetProgress();
		}
		if (Condition != null && Condition.Items != null && Condition.Items.Count != 0)
		{
			((ISequenceEntity)Condition.Items[0]).Status = SequenceEntityStatus.CREATED;
		}
	}

	public void Log(string str)
	{
		Log(str, success: true);
	}

	public void Log(string str, bool success)
	{
		Logger.Info(str);
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		foreach (ISequenceItem item in Instructions.Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
		if (Condition == null)
		{
			return;
		}
		foreach (ISequenceItem item2 in Condition.Items)
		{
			((IDroppable)item2).AfterParentChanged();
		}
	}

	protected void CommonValidate()
	{
		ValidateInstructions(Instructions);
	}

	protected void ValidateInstructions(IfContainer instructions)
	{
		try
		{
			if (instructions.PseudoParent == null)
			{
				instructions.PseudoParent = (ISequenceEntity)this;
			}
			if (instructions.Parent != this.Parent)
			{
				instructions.AttachNewParent(this.Parent);
			}
			foreach (ISequenceItem item in instructions.Items)
			{
				IValidatable val = (item as IValidatable);
				if (val != null)
				{
					val.Validate();
				}
			}
			if (Condition == null)
			{
				return;
			}
			if (Condition.Parent != this.Parent)
			{
				Condition.AttachNewParent(this.Parent);
			}
			foreach (ISequenceItem item2 in Condition.Items)
			{
				IValidatable val2 = (item2 as IValidatable);
				if (val2 != null)
				{
					val2.Validate();
				}
			}
		}
		catch (Exception ex)
		{
			Logger.Info("Exception in ValidateInstructions: " + ex.Message);
		}
	}

	public override void Initialize()
	{
		this.Initialize();
		Instructions.Initialize();
	}

	public virtual bool Validate()
	{
		CommonValidate();
		List<string> list = new List<string>();
		if (Condition != null)
		{
			if (Condition.Items == null || Condition.Items.Count == 0)
			{
				list.Add("The instruction to check must not be empty!");
			}
			else
			{
				ISequenceItem obj = Condition.Items[0];
				IValidatable val = (obj as IValidatable);
				if (val != null)
				{
					val.Validate();
				}
			}
		}
		Issues = list;
		return list.Count == 0;
	}

	public void Add(ISequenceItem item)
	{
		((ISequenceContainer)Instructions).Add(item);
	}

	public void MoveUp(ISequenceItem item)
	{
		((ISequenceContainer)Instructions).MoveUp(item);
	}

	public void MoveDown(ISequenceItem item)
	{
		((ISequenceContainer)Instructions).MoveDown(item);
	}

	public bool Remove(ISequenceItem item)
	{
		return ((ISequenceContainer)Instructions).Remove(item);
	}

	public bool Remove(ISequenceCondition item)
	{
		return ((ISequenceContainer)Instructions).Remove(item);
	}

	public bool Remove(ISequenceTrigger item)
	{
		return ((ISequenceContainer)Instructions).Remove(item);
	}

	public virtual void ResetAll()
	{
		((ISequenceContainer)Instructions).ResetAll();
		this.Status = SequenceEntityStatus.CREATED;
	}

	public Task Interrupt()
	{
		return ((ISequenceContainer)Instructions).Interrupt();
	}

	public ICollection<ISequenceItem> GetItemsSnapshot()
	{
		return ((ISequenceContainer)Instructions).GetItemsSnapshot();
	}
}
