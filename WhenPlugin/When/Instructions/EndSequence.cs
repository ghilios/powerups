using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Stops the entire running sequence at the next safe boundary.</summary>
[ExportMetadata("Name", "End Sequence")]
[ExportMetadata("Description", "Ends the currenty running sequence; the End Sequence instructions will run")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class EndSequence : SequenceItem, IValidatable
{
	protected static ISequenceMediator sequenceMediator;

	protected static ISequenceNavigationVM sequenceNavigationVM;

	private static IProfileService profileService;

	private protected ISequence2VM s2vm;

	public static int instanceNumber;

	private IList<string> issues = new List<string>();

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
	public EndSequence(ISequenceMediator seqMediator, IProfileService pService)
	{
		sequenceMediator = seqMediator;
		profileService = pService;
		if (sequenceNavigationVM == null)
		{
			FieldInfo field = ((object)sequenceMediator).GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field != null)
			{
				sequenceNavigationVM = (ISequenceNavigationVM)field.GetValue(sequenceMediator);
				s2vm = sequenceNavigationVM.Sequence2VM;
			}
		}
		else if (s2vm == null)
		{
			s2vm = sequenceNavigationVM.Sequence2VM;
		}
	}

	public EndSequence(EndSequence copyMe)
		: this(sequenceMediator, profileService)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
		}
	}

	private async Task<bool> SkipToEndOfSequence()
	{
		ISequencer sequencer = s2vm.Sequencer;
		ISequenceItem obj = ((ISequenceContainer)sequencer.MainContainer).Items[0];
		ISequenceContainer startContainer = (obj as ISequenceContainer);
		ISequenceItem obj2 = ((ISequenceContainer)sequencer.MainContainer).Items[1];
		ISequenceContainer targetContainer = (obj2 as ISequenceContainer);
		if ((int)((ISequenceEntity)startContainer).Status == 1)
		{
			try
			{
				await startContainer.Interrupt();
			}
			catch (Exception)
			{
			}
			await Task.Delay(500);
			foreach (ISequenceItem item in startContainer.Items)
			{
				((ISequenceEntity)item).Status = SequenceEntityStatus.FINISHED;
			}
		}
		if ((int)((ISequenceEntity)targetContainer).Status == 1)
		{
			await targetContainer.Interrupt();
		}
		return true;
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		Logger.Info("EndSequence running...");
		if (s2vm != null)
		{
			SkipToEndOfSequence();
		}
		return Task.CompletedTask;
	}

	public override object Clone()
	{
		return new EndSequence(this);
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: EndSequence";
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		ISequenceContainer parent = this.Parent;
		ISequenceContainer val = parent;
		while (parent != null)
		{
			SequenceRootContainer val2 = (parent as SequenceRootContainer);
			if (val2 != null && val2.Items.Count > 1 && (object)val != val2.Items[1])
			{
				list.Add("End Sequence must reside in the Target Area of the sequencer");
			}
			val = parent;
			parent = ((IDroppable)parent).Parent;
		}
		Issues = list;
		return list.Count == 0;
	}
}
