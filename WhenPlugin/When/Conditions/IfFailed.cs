using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Container whose instructions run when a sibling marked instruction fails.</summary>
[ExportMetadata("Name", "If Fails")]
[ExportMetadata("Description", "Executes an instruction set if the predicate instruction failed.")]
[ExportMetadata("Icon", "IfSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class IfFailed : IfCommand
{
	public ICommand DropIntoIfCommand { get; set; }

	[ImportingConstructor]
	public IfFailed()
	{
		base.Condition = new IfContainer();
		((SequenceItem)base.Condition).AttachNewParent(this.Parent);
		base.Condition.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Condition).Name = this.Name;
		((SequenceItem)base.Condition).Icon = this.Icon;
		base.Instructions = new IfContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Instructions).Name = this.Name;
		((SequenceItem)base.Instructions).Icon = this.Icon;
		DropIntoIfCommand = new RelayCommand<DropIntoParameters>(DropIntoCondition, false);
	}

	public IfFailed(IfFailed copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			base.Condition = copyMe.Condition.Clone();
			((SequenceItem)base.Condition).AttachNewParent(this.Parent);
			base.Condition.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Condition).Name = this.Name;
			((SequenceItem)base.Condition).Icon = this.Icon;
			base.Instructions = copyMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = this.Name;
			((SequenceItem)base.Instructions).Icon = this.Icon;
		}
	}

	public override object Clone()
	{
		return new IfFailed(this);
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		ISequenceItem condition = ((SequenceContainer)base.Condition).Items[0];
		if (condition == null)
		{
			this.Status = SequenceEntityStatus.FAILED;
			return;
		}
		((ISequenceEntity)condition).Status = SequenceEntityStatus.CREATED;
		await condition.Run(progress, token);
		if ((int)((ISequenceEntity)condition).Status == 3)
		{
			Log("IfFailed - Triggered by: " + ((ISequenceEntity)condition).Name);
			await ((SequenceItem)base.Instructions).Run(progress, token);
		}
	}

	public void DropIntoCondition(DropIntoParameters parameters)
	{
		lock (IfCommand.lockObj)
		{
			IDroppable source = parameters.Source;
			ISequenceItem val = (source as ISequenceItem);
			ISequenceItem val2 = (ISequenceItem)((((IDroppable)val).Parent == null || parameters.Duplicate) ? ((object)(ISequenceItem)((ICloneable)val).Clone()) : ((object)val));
			if ((object)((IDroppable)val2).Parent != base.Condition)
			{
				ISequenceContainer parent = ((IDroppable)val2).Parent;
				if (parent != null)
				{
					parent.Remove(val2);
				}
				((IDroppable)val2).AttachNewParent((ISequenceContainer)base.Condition);
			}
			((SequenceContainer)base.Condition).Items.Clear();
			((SequenceContainer)base.Condition).Items.Add(val2);
		}
	}

	public override void AfterParentChanged()
	{
		base.AfterParentChanged();
		foreach (ISequenceItem item in ((SequenceContainer)base.Condition).Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
		foreach (ISequenceItem item2 in ((SequenceContainer)base.Instructions).Items)
		{
			((IDroppable)item2).AfterParentChanged();
		}
	}

	public override void ResetAll()
	{
		base.ResetAll();
		((SequenceContainer)base.Condition).ResetAll();
	}

	public override bool Validate()
	{
		CommonValidate();
		return true;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: IfFailed";
	}
}
