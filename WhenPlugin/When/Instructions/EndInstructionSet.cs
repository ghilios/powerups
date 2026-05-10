using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Terminates execution of the enclosing instruction set / sequence container.</summary>
[ExportMetadata("Name", "End Instruction Set")]
[ExportMetadata("Description", "Ends the currenty running sequence; the End Sequence instructions will run")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class EndInstructionSet : SequenceItem, IValidatable
{
	private IList<string> issues = new List<string>();

	private string iInstructionSetName = "";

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
	public string InstructionSetName
	{
		get
		{
			return iInstructionSetName;
		}
		set
		{
			iInstructionSetName = value;
			this.RaisePropertyChanged("InstructionSetName");
		}
	}

	public List<string> InstructionSetNames
	{
		get
		{
			List<string> list = new List<string>();
			ISequenceContainer val = this.Parent;
			while (val != null)
			{
				if (!(val is IfContainer) && ((ISequenceEntity)val).Name != null && ((ISequenceEntity)val).Name.Length > 0)
				{
					list.Add(((ISequenceEntity)val).Name);
				}
				if (val is IfContainer { PseudoParent: not null } ifContainer)
				{
					ISequenceEntity pseudoParent = ifContainer.PseudoParent;
					ISequenceContainer val2 = (pseudoParent as ISequenceContainer);
					if (val2 != null)
					{
						val = val2;
						continue;
					}
				}
				val = ((IDroppable)val).Parent;
			}
			return list;
		}
		set
		{
		}
	}

	[ImportingConstructor]
	public EndInstructionSet()
	{
	}

	public EndInstructionSet(EndInstructionSet copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			InstructionSetName = copyMe.InstructionSetName;
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Logger.Info("EndInstructionSet running...");
		ISequenceContainer val = FindInstructionSet();
		if (val != null)
		{
			val.Interrupt();
			((ISequenceEntity)val).Status = SequenceEntityStatus.FINISHED;
		}
		return Task.CompletedTask;
	}

	public override object Clone()
	{
		return new EndInstructionSet(this);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: EndSequence";
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
	}

	public ISequenceContainer FindInstructionSet()
	{
		if (InstructionSetName == null)
		{
			return null;
		}
		ISequenceEntity val = (ISequenceEntity)this.Parent;
		while (val != null)
		{
			if (val.Name != null && val.Name.Trim().ToLower().Equals(InstructionSetName.Trim().ToLower(), StringComparison.OrdinalIgnoreCase))
			{
				ISequenceContainer val2 = (val as ISequenceContainer);
				if (val2 != null)
				{
					return val2;
				}
			}
			if (val is IfContainer { PseudoParent: not null } ifContainer)
			{
				ISequenceEntity pseudoParent = ifContainer.PseudoParent;
				ISequenceContainer val3 = (pseudoParent as ISequenceContainer);
				if (val3 != null)
				{
					val = (ISequenceEntity)val3;
					continue;
				}
			}
			val = (ISequenceEntity)(object)((IDroppable)val).Parent;
		}
		return null;
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (Symbol.IsAttachedToRoot((ISequenceEntity)this))
		{
			if (InstructionSetName == null || InstructionSetName.Length == 0)
			{
				InstructionSetName = InstructionSetNames[0];
			}
			else if (FindInstructionSet() == null)
			{
				list.Add("The instruction set name cannot be found!");
			}
		}
		Issues = list;
		return list.Count == 0;
	}
}
