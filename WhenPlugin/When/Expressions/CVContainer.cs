using System;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Core.Locale;
using NINA.Core.MyMessageBox;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Container.ExecutionStrategy;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;

namespace WhenPlugin.When;

/// <summary>Sequence container that owns a set of Constants/Variables/Expressions for the current scope.</summary>
[ExportMetadata("Name", "Constant/Variable Container")]
[ExportMetadata("Description", "A container for Constant and Variable definitions, and Annotations.")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[Export(typeof(ISequenceContainer))]
public class CVContainer : SequenceContainer, IValidatable
{
	protected static ISequenceMediator sequenceMediator;

	protected static ISequenceNavigationVM sequenceNavigationVM;

	protected static TemplateController ninaTemplateController;

	private static ISequencerFactory sequencerFactory;

	private RelayCommand addTemplate;

	public ICommand AddTemplateCommand
	{
		get
		{
			RelayCommand obj = addTemplate;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand(AddTemplate, false);
				RelayCommand val2 = val;
				addTemplate = val;
				obj = val2;
			}
			return (ICommand)obj;
		}
	}

	public bool ShowAddTemplate { get; set; }

	[ImportingConstructor]
	public CVContainer(ISequenceMediator seqMediator)
		: base((IExecutionStrategy)new SequentialStrategy())
	{
		sequenceMediator = seqMediator;
		if (ninaTemplateController != null)
		{
			return;
		}
		FieldInfo field = ((object)sequenceMediator).GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
		if (field != null)
		{
			sequenceNavigationVM = (ISequenceNavigationVM)field.GetValue(sequenceMediator);
			ISequence2VM sequence2VM = sequenceNavigationVM.Sequence2VM;
			if (sequence2VM != null)
			{
				sequencerFactory = sequence2VM.SequencerFactory;
				ninaTemplateController = (TemplateController)((object)sequence2VM).GetType().GetRuntimeProperty("TemplateController").GetValue(sequence2VM);
			}
		}
	}

	public CVContainer(CVContainer copyMe)
		: this(sequenceMediator)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
		}
	}

	public CVContainer(IExecutionStrategy strategy)
		: base(strategy)
	{
	}

	public override object Clone()
	{
		CVContainer cVContainer = new CVContainer(this);
		cVContainer.Icon = this.Icon;
		cVContainer.Name = this.Name;
		cVContainer.Items = new ObservableCollection<ISequenceItem>(this.Items.Select(delegate(ISequenceItem i)
		{
			object obj = ((ICloneable)i).Clone();
			return (ISequenceItem)((obj is ISequenceItem) ? obj : null);
		}));
		CVContainer cVContainer2 = cVContainer;
		foreach (ISequenceItem item in cVContainer2.Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)cVContainer2);
		}
		return cVContainer2;
	}

	public override bool Validate()
	{
		return this.Validate();
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		foreach (ISequenceItem item in this.Items)
		{
			((IDroppable)item).AfterParentChanged();
		}
	}

	private void AddTemplate()
	{
		object obj = this.Clone();
		ISequenceContainer clonedContainer = (ISequenceContainer)((obj is ISequenceContainer) ? obj : null);
		((IDroppable)clonedContainer).AttachNewParent((ISequenceContainer)null);
		clonedContainer.ResetAll();
		bool flag = true;
		bool flag2 = ninaTemplateController.UserTemplates.Any((TemplatedSequenceContainer t) => ((ISequenceEntity)t.Container).Name == ((ISequenceEntity)clonedContainer).Name);
		if (flag2)
		{
			flag = MyMessageBox.Show(string.Format(Loc.Instance["LblTemplate_OverwriteTemplateMessageBox_Text"], ((ISequenceEntity)clonedContainer).Name), Loc.Instance["LblTemplate_OverwriteTemplateMessageBox_Caption"], MessageBoxButton.OKCancel, MessageBoxResult.Cancel) == MessageBoxResult.OK;
		}
		if (flag)
		{
			ninaTemplateController.AddNewUserTemplate(clonedContainer);
			if (flag2)
			{
				Notification.ShowSuccess(string.Format(Loc.Instance["LblTemplate_Updated"], ((ISequenceEntity)clonedContainer).Name));
			}
			else
			{
				Notification.ShowSuccess(string.Format(Loc.Instance["LblTemplate_Created"], ((ISequenceEntity)clonedContainer).Name));
			}
		}
	}
}
