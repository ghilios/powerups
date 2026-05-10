using System;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Sequence container used as a template — its children are deep-cloned when the template is invoked.</summary>
[ExportMetadata("Name", "Foo")]
[ExportMetadata("Description", "")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class TemplateContainer : IfContainer
{
	private object lockObj = new object();

	public ICommand DropIntoTemplateCommand { get; set; }

	public TemplateContainer()
	{
		DropIntoTemplateCommand = new RelayCommand<DropIntoParameters>(DropIntoTemplate, false);
	}

	public TemplateContainer(TemplateContainer copyMe)
		: this()
	{
		this.Items = new ObservableCollection<ISequenceItem>(this.Items.Select(delegate(ISequenceItem i)
		{
			object obj = ((ICloneable)i).Clone();
			return (ISequenceItem)((obj is ISequenceItem) ? obj : null);
		}));
		foreach (ISequenceItem item in this.Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)this);
		}
		this.AttachNewParent(copyMe.Parent);
	}

	public override TemplateContainer Clone()
	{
		return new TemplateContainer(this);
	}

	public override string ToString()
	{
		if (base.PseudoParent != null)
		{
			return "Template Container " + ((object)base.PseudoParent).ToString();
		}
		return "TemplateContainer?";
	}

	public void DropIntoTemplate(DropIntoParameters parameters)
	{
		lock (lockObj)
		{
			IDroppable source = parameters.Source;
			TemplatedSequenceContainer selectedTemplate = (source as TemplatedSequenceContainer);
			((TemplateByReference)(object)(parameters.Target as TemplateContainer).PseudoParent).SelectedTemplate = selectedTemplate;
		}
	}
}
