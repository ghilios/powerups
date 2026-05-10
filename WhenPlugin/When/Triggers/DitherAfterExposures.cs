using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyGuider;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Guider;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger that dithers the guider every N exposures, where N is an expression.</summary>
[ExportMetadata("Name", "Dither After Exposures +")]
[ExportMetadata("Description", "Lbl_SequenceTrigger_Guider_DitherAfterExposures_Description")]
[ExportMetadata("Icon", "DitherSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class DitherAfterExposures : SequenceTrigger, IValidatable
{
	private IGuiderMediator guiderMediator;

	private IImageHistoryVM history;

	private IProfileService profileService;

	private Expr _AfterExpr;

	private int lastTriggerId;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public Expr AfterExpr
	{
		get
		{
			return _AfterExpr;
		}
		set
		{
			_AfterExpr = value;
			this.RaisePropertyChanged("AfterExpr");
		}
	}

	public int AfterExposures
	{
		get
		{
			return (int)AfterExpr.Value;
		}
		set
		{
			if (AfterExpr != null)
			{
				AfterExpr.Expression = value.ToString();
			}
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
			issues = ImmutableList.CreateRange(value);
			this.RaisePropertyChanged("Issues");
		}
	}

	public int ProgressExposures
	{
		get
		{
			if (AfterExposures <= 0)
			{
				return 0;
			}
			return history.ImageHistory.Count % AfterExposures;
		}
	}

	[ImportingConstructor]
	public DitherAfterExposures(IGuiderMediator guiderMediator, IImageHistoryVM history, IProfileService profileService)
	{
		this.guiderMediator = guiderMediator;
		this.history = history;
		this.profileService = profileService;
		AfterExposures = 1;
		((SequenceContainer)this.TriggerRunner).Add((ISequenceItem)new Dither(guiderMediator, profileService));
		AfterExpr = new Expr((ISequenceEntity)this);
	}

	private DitherAfterExposures(DitherAfterExposures cloneMe)
		: this(cloneMe.guiderMediator, cloneMe.history, cloneMe.profileService)
	{
		this.CopyMetaData((SequenceTrigger)cloneMe);
	}

	public override object Clone()
	{
		DitherAfterExposures ditherAfterExposures = new DitherAfterExposures(this);
		ditherAfterExposures.TriggerRunner = (SequentialContainer)((SequenceItem)this.TriggerRunner).Clone();
		ditherAfterExposures.AfterExpr = new Expr((ISequenceEntity)ditherAfterExposures, AfterExpr.Expression, "Integer", SetAfter, 1.0);
		return ditherAfterExposures;
	}

	public void SetAfter(Expr expr)
	{
		this.RaisePropertyChanged("AfterExposures");
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		AfterExpr.Validate();
		this.RaisePropertyChanged("AfterExposures");
	}

	public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (AfterExpr.Value > 0.0)
		{
			lastTriggerId = history.ImageHistory.Count;
			await ((SequenceItem)this.TriggerRunner).Run(progress, token);
		}
	}

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		if (nextItem == null)
		{
			return false;
		}
		IExposureItem val = (nextItem as IExposureItem);
		if (val == null)
		{
			return false;
		}
		if (val.ImageType != "LIGHT")
		{
			return false;
		}
		this.RaisePropertyChanged("ProgressExposures");
		if (lastTriggerId > history.ImageHistory.Count)
		{
			lastTriggerId = 0;
		}
		bool flag = lastTriggerId < history.ImageHistory.Count && history.ImageHistory.Count > 0 && ProgressExposures == 0;
		if (flag)
		{
			ISequenceContainer parent = this.Parent;
			TimeSpan estimatedDuration = ((SequenceContainer)this.TriggerRunner).GetItemsSnapshot().First().GetEstimatedDuration();
			TimeSpan? obj = ((nextItem != null) ? new TimeSpan?(nextItem.GetEstimatedDuration()) : ((TimeSpan?)null));
			if (ItemUtility.IsTooCloseToMeridianFlip(parent, (estimatedDuration + obj) ?? TimeSpan.Zero))
			{
				Logger.Warning("Dither should be triggered, however the meridian flip is too close to be executed");
				flag = false;
			}
		}
		return flag;
	}

	public override string ToString()
	{
		return $"Trigger: {"DitherAfterExposures"}, After Exposures: {AfterExposures}";
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		GuiderInfo info = ((IDeviceMediator<IGuiderVM, IGuiderConsumer, GuiderInfo>)(object)guiderMediator).GetInfo();
		if (AfterExposures > 0 && !((DeviceInfo)info).Connected)
		{
			list.Add(Loc.Instance["LblGuiderNotConnected"]);
		}
		AfterExpr.Validate();
		this.RaisePropertyChanged("AfterExposures");
		Issues = list;
		return list.Count == 0;
	}
}
