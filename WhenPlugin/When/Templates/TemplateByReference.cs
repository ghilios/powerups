using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Accord.Math;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.MyMessageBox;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Inserts a template by reference rather than by copy — edits to the source template propagate to all callers.</summary>
[ExportMetadata("Name", "Template by Reference")]
[ExportMetadata("Description", "Incorporate a template by reference.  Please read the description on the plugin page.")]
[ExportMetadata("Icon", "BoxClosedSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class TemplateByReference : IfCommand, IValidatable
{
	protected static ISequenceMediator sequenceMediator;

	protected static ISequenceNavigationVM sequenceNavigationVM;

	protected static TemplateController ninaTemplateController;

	protected static TemplateControllerLite templateController;

	private static SequenceJsonConverter sequenceJsonConverter;

	private static IProfileService profileService;

	private static ISequencerFactory sequencerFactory;

	public static int instanceNumber;

	private IfContainer iInstructions;

	private string iTemplateName;

	private TemplatedSequenceContainer selectedTemplate;

	private Stack<string> cycleStack = new Stack<string>();

	public int Id { get; set; }

	[JsonProperty]
	public string TemplateName
	{
		get
		{
			return iTemplateName;
		}
		set
		{
			iTemplateName = value;
			this.RaisePropertyChanged("TemplateName");
		}
	}

	public bool TemplateNameIsTrue => TemplateName == null;

	public IList<TemplatedSequenceContainer> Templates
	{
		get
		{
			lock (TemplateControllerLite.TemplateLock)
			{
				return templateController.TBRTemplates;
			}
		}
	}

	public TemplatedSequenceContainer[] SortedTemplates
	{
		get
		{
			lock (TemplateControllerLite.TemplateLock)
			{
				_ = Templates;
				TemplatedSequenceContainer[] array = Templates.ToArray();
				Accord.Math.Vector.Sort<TemplatedSequenceContainer>(array, (Comparison<TemplatedSequenceContainer>)TemplateCompare, false, true);
				return array;
			}
		}
	}

	public TemplatedSequenceContainer SelectedTemplate
	{
		get
		{
			return selectedTemplate;
		}
		set
		{
			if (value == null)
			{
				value = FindTemplate(TemplateName);
				if (value == null)
				{
					return;
				}
			}
			foreach (ISequenceItem item in ((SequenceContainer)base.Instructions).Items)
			{
				if (!(item is CVContainer cVContainer))
				{
					continue;
				}
				foreach (ISequenceItem item2 in cVContainer.Items)
				{
					if (item2 is SetVariable setVariable)
					{
						ISequenceContainer val = setVariable.SParent();
						if (val != null)
						{
							Symbol.SymbolDictionary value2 = null;
							Symbol.SymbolCache.TryGetValue(val, out value2);
							value2?.Remove(setVariable.Identifier, out var _);
						}
					}
				}
			}
			selectedTemplate = value;
			if (((SequenceContainer)base.Instructions).Items.Count > 0)
			{
				((SequenceContainer)base.Instructions).Items.Clear();
			}
			TemplateName = ((ISequenceEntity)selectedTemplate.Container).Name;
			((SequenceContainer)base.Instructions).Items.Add((ISequenceItem)(ISequenceContainer)((ICloneable)SelectedTemplate.Container).Clone());
			foreach (ISequenceItem item3 in ((SequenceContainer)base.Instructions).Items)
			{
				((IDroppable)item3).AttachNewParent((ISequenceContainer)base.Instructions);
			}
			this.RaisePropertyChanged("SelectedTemplate");
			this.RaisePropertyChanged("TemplateNameIsTrue");
			Validate();
		}
	}

	[ImportingConstructor]
	public TemplateByReference(ISequenceMediator seqMediator, IProfileService pService)
	{
		sequenceMediator = seqMediator;
		profileService = pService;
		base.Instructions = new TemplateContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Instructions).Name = this.Name;
		((SequenceItem)base.Instructions).Icon = this.Icon;
		this.Name = this.Name;
		Id = ++instanceNumber;
		if (sequenceNavigationVM != null && templateController != null)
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
				field = ((object)ninaTemplateController).GetType().GetField("sequenceJsonConverter", BindingFlags.Instance | BindingFlags.NonPublic);
				sequenceJsonConverter = (SequenceJsonConverter)field.GetValue(ninaTemplateController);
				templateController = new TemplateControllerLite(sequenceJsonConverter, profileService);
			}
		}
	}

	[OnSerializing]
	public void OnSerializingMethod(StreamingContext context)
	{
		iInstructions = base.Instructions;
		base.Instructions = new TemplateContainer();
	}

	[OnSerialized]
	public void OnSerializedMethod(StreamingContext context)
	{
		base.Instructions = iInstructions;
	}

	public TemplateByReference(TemplateByReference copyMe)
		: this(sequenceMediator, profileService)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			try
			{
				base.Instructions = (TemplateContainer)copyMe.Instructions.Clone();
			}
			catch (Exception)
			{
				base.Instructions = copyMe.Instructions.Clone();
			}
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = this.Name;
			((SequenceItem)base.Instructions).Icon = this.Icon;
		}
	}

	private int TemplateCompare(TemplatedSequenceContainer a, TemplatedSequenceContainer b)
	{
		return string.Compare(((ISequenceEntity)a.Container).Name, ((ISequenceEntity)b.Container).Name);
	}

	public override object Clone()
	{
		if (TemplateName != null && cycleStack.Contains(TemplateName))
		{
			Notification.ShowError("The template '" + TemplateName + "' is recursive.  Please don't do that.");
			TemplateName = "{Error}";
			throw new Exception("Recursive Template");
		}
		if (TemplateName != null)
		{
			cycleStack.Push(TemplateName);
		}
		TemplateByReference result = new TemplateByReference(this)
		{
			TemplateName = TemplateName
		};
		if (TemplateName != null && templateController != null)
		{
			TemplatedSequenceContainer val = FindTemplate(TemplateName);
			if (val != null)
			{
				SelectedTemplate = val;
				TemplateName = ((ISequenceEntity)val.Container).Name;
				this.RaisePropertyChanged("TemplateNameIsTrue");
			}
		}
		if (TemplateName != null)
		{
			cycleStack.Pop();
		}
		return result;
	}

	private TemplatedSequenceContainer FindTemplate(string name)
	{
		lock (TemplateControllerLite.TemplateLock)
		{
			for (int i = 0; i < 4; i++)
			{
				try
				{
					foreach (TemplatedSequenceContainer template in Templates)
					{
						if (((ISequenceEntity)template.Container).Name.Equals(name))
						{
							return template;
						}
					}
				}
				catch (Exception)
				{
					Thread.Sleep(100);
				}
			}
			return null;
		}
	}

	public override void ResetProgress()
	{
		base.ResetProgress();
		this.Status = SequenceEntityStatus.DISABLED;
		this.ShowMenu = false;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		await ((SequenceItem)base.Instructions).Run(progress, token);
	}

	private void UpdateChangedTemplates(string name)
	{
		if (name == null)
		{
			return;
		}
		for (ISequenceContainer parent = this.Parent; parent != null; parent = ((IDroppable)parent).Parent)
		{
			SequenceRootContainer val = (parent as SequenceRootContainer);
			if (val != null)
			{
				try
				{
					UpdateChangedTemplate((ISequenceContainer)val, name.Split('.')[0]);
					break;
				}
				catch (Exception ex)
				{
					Logger.Warning("Exception trying to parse template file name: " + name + " Error: " + ex.Message);
					break;
				}
			}
		}
	}

	private void UpdateChangedTemplate(ISequenceContainer p, string name)
	{
		foreach (ISequenceItem item in p.Items)
		{
			ISequenceContainer val = (item as ISequenceContainer);
			if (val != null)
			{
				UpdateChangedTemplate(val, name);
			}
			else if (item is TemplateByReference templateByReference && templateByReference != null && templateByReference.TemplateName.Equals(name) && MyMessageBox.Show("An instruction set named '" + ((ISequenceEntity)templateByReference.Parent).Name + "' includes a reference to template '" + name + "', which has just been changed.  Do you want this instruction set to be updated as well?", "Update instruction set?", MessageBoxButton.YesNo, MessageBoxResult.No) == MessageBoxResult.Yes)
			{
				templateByReference.SelectedTemplate = FindTemplate(name);
				templateByReference.Log("Updated due to '" + name + "' changed, " + ((ISequenceEntity)templateByReference.SelectedTemplate.Container).Name);
				Notification.ShowSuccess("The instruction set '" + ((ISequenceEntity)templateByReference.Parent).Name + "' has been updated.");
			}
		}
	}

	public override void AfterParentChanged()
	{
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
	}

	public override bool Validate()
	{
		if (templateController == null)
		{
			return true;
		}
		if (!Symbol.IsAttachedToRoot((ISequenceEntity)this))
		{
			return true;
		}
		List<string> list = new List<string>();
		if (SelectedTemplate == null && TemplateName == null)
		{
			list.Add("A template must be selected!");
		}
		else if (TemplateName != null && SelectedTemplate == null)
		{
			TemplatedSequenceContainer val = FindTemplate(TemplateName);
			if (val != null)
			{
				SelectedTemplate = val;
			}
			else
			{
				list.Add("The specified template '" + TemplateName + "' was not found.");
			}
		}
		else if (SelectedTemplate == null)
		{
			list.Add("The specified template '" + TemplateName + "' was not found.");
		}
		if (templateController.Updated)
		{
			SelectedTemplate = FindTemplate(TemplateName);
			_ = SortedTemplates;
			this.RaisePropertyChanged("SortedTemplates");
			UpdateChangedTemplates(templateController.UpdatedFile);
		}
		foreach (ISequenceItem item in ((SequenceContainer)base.Instructions).Items)
		{
			IValidatable val2 = (item as IValidatable);
			if (val2 != null)
			{
				val2.Validate();
			}
		}
		base.Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"TemplateByReference"}, TemplateName: {TemplateName}";
	}
}
