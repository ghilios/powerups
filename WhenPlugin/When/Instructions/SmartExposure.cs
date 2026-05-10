using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.FilterWheel;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Trigger.Guider;
using NINA.Sequencer.Utility;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Powerups-enhanced replacement for NINA's Smart Exposure — adds expression-driven binning, filter, ROI etc.</summary>
[ExportMetadata("Name", "Smart Exposure +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Imaging_SmartExposure_Description")]
[ExportMetadata("Icon", "CameraSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class SmartExposure : SequentialContainer, IImmutableContainer
{
	private static IProfileService ProfileService;

	private static IFilterWheelMediator FilterWheelMediator;

	private static IImageHistoryVM ImageHistoryVM;

	private static IGuiderMediator GuiderMediator;

	private InstructionErrorBehavior errorBehavior;

	private int attempts = 1;

	private int iterationCount;

	private List<string> iFilterNames = new List<string>();

	private string iFilterExpr;

	private int iFilter = -1;

	private string iROIOption = "None";

	[JsonProperty]
	public Expr IterExpr { get; set; }

	[JsonProperty]
	public Expr DExpr { get; set; }

	[JsonProperty]
	public Expr FExpr { get; set; }

	[JsonProperty]
	public Expr RExpr { get; set; }

	[JsonProperty]
	public Expr XExpr { get; set; }

	[JsonProperty]
	public Expr YExpr { get; set; }

	[JsonProperty]
	public Expr WExpr { get; set; }

	[JsonProperty]
	public Expr HExpr { get; set; }

	[JsonProperty]
	public override InstructionErrorBehavior ErrorBehavior
	{
		get
		{
			return errorBehavior;
		}
		set
		{
			errorBehavior = value;
			foreach (ISequenceItem item in this.Items)
			{
				item.ErrorBehavior = errorBehavior;
			}
			this.RaisePropertyChanged("ErrorBehavior");
		}
	}

	[JsonProperty]
	public override int Attempts
	{
		get
		{
			return attempts;
		}
		set
		{
			if (value <= 0)
			{
				return;
			}
			attempts = value;
			foreach (ISequenceItem item in this.Items)
			{
				item.Attempts = attempts;
			}
			this.RaisePropertyChanged("Attempts");
		}
	}

	public bool CanSubsample
	{
		get
		{
			return GetTakeExposure()?.CanSubsample ?? false;
		}
		set
		{
		}
	}

	[JsonProperty]
	public string IterationsExpr
	{
		get
		{
			return null;
		}
		set
		{
			IterExpr.Expression = value;
		}
	}

	public int IterationCount
	{
		get
		{
			return iterationCount;
		}
		set
		{
			if (this.Conditions.Count != 0)
			{
				ISequenceCondition obj = this.Conditions[0];
				LoopCondition val = (obj as LoopCondition);
				int num = (val.Iterations = value);
				iterationCount = num;
			}
		}
	}

	public List<string> FilterNames
	{
		get
		{
			return iFilterNames;
		}
		set
		{
			iFilterNames = value;
		}
	}

	public string SelectedFilter { get; set; }

	public bool CVFilter { get; set; }

	[JsonProperty]
	public string FilterExpr
	{
		get
		{
			return iFilterExpr;
		}
		set
		{
			if (value == null)
			{
				value = "(Current)";
			}
			if (value.Length == 0)
			{
				value = "(Current)";
			}
			iFilterExpr = value;
			FExpr.Expression = value;
			FExpr.IsExpression = true;
			ObserveAllCollection<FilterInfo> filterWheelFilters = ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters;
			Filter = -1;
			CVFilter = false;
			foreach (FilterInfo item in (Collection<FilterInfo>)filterWheelFilters)
			{
				if (item.Name.Equals(value))
				{
					Filter = item.Position;
					FExpr.Value = Filter;
					FExpr.Error = null;
					break;
				}
			}
			if (Filter == -1 && !value.Equals("(Current)"))
			{
				CVFilter = true;
				if (FExpr.Error == null && FExpr.Value < (double)((Collection<FilterInfo>)filterWheelFilters).Count)
				{
					Filter = (int)FExpr.Value;
				}
			}
			SetFInfo();
			this.RaisePropertyChanged("CVFilter");
			this.RaisePropertyChanged("FilterExpr");
		}
	}

	public int Filter
	{
		get
		{
			return iFilter;
		}
		set
		{
			iFilter = value;
			this.RaisePropertyChanged("Filter");
		}
	}

	public string[] ROIOptions
	{
		get
		{
			return new string[3] { "None", "ROI", "Dimensions" };
		}
		set
		{
		}
	}

	[JsonProperty]
	public string ROIOption
	{
		get
		{
			return iROIOption;
		}
		set
		{
			iROIOption = value;
			TakeExposure takeExposure = GetTakeExposure();
			if (takeExposure != null)
			{
				takeExposure.ROIType = value.Equals("ROI");
			}
			this.RaisePropertyChanged("ROIOption");
			this.RaisePropertyChanged("IsROI");
			this.RaisePropertyChanged("IsDimensions");
		}
	}

	[JsonProperty]
	public bool IsDimensions
	{
		get
		{
			return iROIOption.Equals("Dimensions");
		}
		set
		{
		}
	}

	[JsonProperty]
	public bool IsROI
	{
		get
		{
			return iROIOption.Equals("ROI");
		}
		set
		{
		}
	}

	[JsonProperty]
	public string DitherExpr
	{
		get
		{
			return null;
		}
		set
		{
			DExpr.Expression = value;
			this.RaisePropertyChanged("DitherExpr");
		}
	}

	public int DitherCount
	{
		get
		{
			return (this.Triggers[0] as DitherAfterExposures).AfterExposures;
		}
		set
		{
			if (this.Triggers.Count != 0)
			{
				(this.Triggers[0] as DitherAfterExposures).AfterExposures = value;
				this.RaisePropertyChanged("DitherCount");
			}
		}
	}

	[OnDeserializing]
	public void OnDeserializing(StreamingContext context)
	{
		this.Items.Clear();
		this.Conditions.Clear();
		this.Triggers.Clear();
	}

	[ImportingConstructor]
	public SmartExposure(IProfileService profileService, ICameraMediator cameraMediator, IImagingMediator imagingMediator, IImageSaveMediator imageSaveMediator, IImageHistoryVM imageHistoryVM, IFilterWheelMediator filterWheelMediator, IGuiderMediator guiderMediator)
		: this(null, (ISequenceItem)new SwitchFilter(profileService, filterWheelMediator), new TakeExposure(profileService, cameraMediator, imagingMediator, imageSaveMediator, imageHistoryVM), new LoopCondition(), new DitherAfterExposures(guiderMediator, imageHistoryVM, profileService))
	{
		ProfileService = profileService;
		FilterWheelMediator = filterWheelMediator;
		ImageHistoryVM = imageHistoryVM;
		GuiderMediator = guiderMediator;
		IterExpr = new Expr((ISequenceEntity)this, "", "Integer");
		DExpr = new Expr((ISequenceEntity)this, "", "Integer");
		FExpr = new Expr((ISequenceEntity)this, "", "Integer");
		RExpr = new Expr((ISequenceEntity)this, "", "Integer");
		XExpr = new Expr((ISequenceEntity)this, "", "Integer");
		YExpr = new Expr((ISequenceEntity)this, "", "Integer");
		WExpr = new Expr((ISequenceEntity)this, "", "Integer");
		HExpr = new Expr((ISequenceEntity)this, "", "Integer");
	}

	public SmartExposure(SmartExposure cloneMe, ISequenceItem switchFilter, TakeExposure takeExposure, LoopCondition loopCondition, DitherAfterExposures ditherAfterExposures)
	{
		this.Add(switchFilter);
		this.Add((ISequenceItem)takeExposure);
		this.Add((ISequenceCondition)loopCondition);
		this.Add((ISequenceTrigger)ditherAfterExposures);
		this.IsExpanded = false;
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceItem)cloneMe);
			IterExpr = new Expr((ISequenceEntity)this, cloneMe.IterExpr.Expression, "Integer", SetIterationCount, 1.0);
			DExpr = new Expr((ISequenceEntity)this, cloneMe.DExpr.Expression, "Integer", SetDitherCount, 0.0);
			FExpr = new Expr((ISequenceEntity)this, cloneMe.FExpr.Expression, "Integer");
			RExpr = new Expr((ISequenceEntity)this, cloneMe.RExpr.Expression, "Integer", SetROI, 100.0);
			FilterExpr = cloneMe.FilterExpr;
			ROIOption = cloneMe.ROIOption;
			IsROI = cloneMe.IsROI;
			IsDimensions = cloneMe.IsDimensions;
			XExpr = new Expr((ISequenceEntity)this, cloneMe.XExpr.Expression, "Integer", SetX, 0.0);
			YExpr = new Expr((ISequenceEntity)this, cloneMe.YExpr.Expression, "Integer", SetY, 0.0);
			WExpr = new Expr((ISequenceEntity)this, cloneMe.WExpr.Expression, "Integer", SetWidth, 0.0);
			HExpr = new Expr((ISequenceEntity)this, cloneMe.HExpr.Expression, "Integer", SetHeight, 0.0);
		}
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		this.Validate();
	}

	public void SetX(Expr expr)
	{
		int num = (int)expr.Value;
		TakeExposure takeExposure = GetTakeExposure();
		if (takeExposure != null && WExpr != null && (num < 0 || (double)num + WExpr.Value > (double)takeExposure.CameraInfo.XSize))
		{
			expr.Error = "Invalid dimensions";
		}
		if (WExpr != null)
		{
			WExpr.Evaluate();
		}
	}

	public void SetY(Expr expr)
	{
		int num = (int)expr.Value;
		TakeExposure takeExposure = GetTakeExposure();
		if (takeExposure != null && HExpr != null && (num < 0 || (double)num + HExpr.Value > (double)takeExposure.CameraInfo.YSize))
		{
			expr.Error = "Invalid dimensions";
		}
		if (HExpr != null)
		{
			HExpr.Evaluate();
		}
	}

	public void SetWidth(Expr expr)
	{
		int num = (int)expr.Value;
		TakeExposure takeExposure = GetTakeExposure();
		if (takeExposure != null && XExpr != null && (num < 0 || (double)num + XExpr.Value > (double)takeExposure.CameraInfo.XSize))
		{
			expr.Error = "Invalid dimensions";
		}
		if (XExpr != null)
		{
			XExpr.Evaluate();
		}
	}

	public void SetHeight(Expr expr)
	{
		int num = (int)expr.Value;
		TakeExposure takeExposure = GetTakeExposure();
		if (takeExposure != null && YExpr != null && (num < 0 || (double)num + YExpr.Value > (double)takeExposure.CameraInfo.YSize))
		{
			expr.Error = "Invalid dimensions";
		}
		if (YExpr != null)
		{
			YExpr.Evaluate();
		}
	}

	public ISequenceItem GetSwitchFilter()
	{
		SwitchFilter switchFilter = this.Items[0] as SwitchFilter;
		if (switchFilter == null)
		{
			ISequenceItem val = this.Items[0];
			if (val != null)
			{
				return val;
			}
			switchFilter = new SwitchFilter(ProfileService, FilterWheelMediator);
			ISequenceItem obj = this.Items[0];
			// The existing item may be NINA's vanilla SwitchFilter (FilterInfo-based);
			// copy its filter name onto the Powerups SwitchFilter as an expression.
			NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter val2 =
				obj as NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter;
			if (val2 != null && val2.Filter != null)
			{
				switchFilter.FilterExpr = val2.Filter.Name;
			}
			this.Items[0] = (ISequenceItem)switchFilter;
		}
		return (ISequenceItem)(object)(this.Items[0] as SwitchFilter);
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (CVFilter)
		{
			FilterExpr = FilterExpr;
		}
		return this.Execute(progress, token);
	}

	public TakeExposure GetTakeExposure()
	{
		if (this.Items.Count > 1)
		{
			return this.Items[1] as TakeExposure;
		}
		return null;
	}

	public DitherAfterExposures GetDitherAfterExposures()
	{
		return this.Triggers[0] as DitherAfterExposures;
	}

	public LoopCondition GetLoopCondition()
	{
		ISequenceCondition obj = this.Conditions[0];
		return (obj as LoopCondition);
	}

	public void SetIterationCount(Expr expr)
	{
		IterationCount = (int)expr.Value;
	}

	private void SetFInfo()
	{
		SwitchFilter switchFilter = ((this.Items.Count == 0) ? null : (GetSwitchFilter() as SwitchFilter));
		if (switchFilter == null)
		{
			return;
		}
		FilterWheelInfo info = ((IDeviceMediator<IFilterWheelVM, IFilterWheelConsumer, FilterWheelInfo>)(object)FilterWheelMediator).GetInfo();
		ObserveAllCollection<FilterInfo> filterWheelFilters = ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters;
		if (Filter == -1)
		{
			if (((DeviceInfo)info).Connected && info.SelectedFilter != null)
			{
				Filter = info.SelectedFilter.Position;
			}
			switchFilter.FilterExpr = null;
		}
		else if (Filter < ((Collection<FilterInfo>)filterWheelFilters).Count)
		{
			switchFilter.FilterExpr = FilterExpr;
		}
	}

	public void SetFilter(Expr expr)
	{
	}

	public void SetROI(Expr expr)
	{
		if (expr.Value < 0.0 || expr.Value > 100.0)
		{
			expr.Error = "ROI must be between 0 and 100 (percent)";
		}
		else if (GetTakeExposure() != null)
		{
			GetTakeExposure().ROI = expr.Value;
		}
	}

	public void SetDitherCount(Expr expr)
	{
		DitherCount = (int)expr.Value;
	}

	public override bool Validate()
	{
		try
		{
			List<string> list = new List<string>();
			ISequenceItem switchFilter = GetSwitchFilter();
			TakeExposure takeExposure = GetTakeExposure();
			DitherAfterExposures ditherAfterExposures = GetDitherAfterExposures();
			bool flag = true;
			flag = takeExposure.Validate() && flag;
			list.AddRange(takeExposure.Issues);
			if (switchFilter is SwitchFilter { FInfo: not null } switchFilter2)
			{
				flag = switchFilter2.Validate() && flag;
				list.AddRange(switchFilter2.Issues);
			}
			if (ditherAfterExposures.AfterExposures > 0)
			{
				flag = ditherAfterExposures.Validate() && flag;
				list.AddRange(ditherAfterExposures.Issues);
			}
			SetFInfo();
			if (FilterNames.Count == 0)
			{
				foreach (FilterInfo item in (Collection<FilterInfo>)ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters)
				{
					FilterNames.Add(item.Name);
				}
				this.RaisePropertyChanged("FilterNames");
			}
			Expr.AddExprIssues(list, IterExpr, DExpr, RExpr, XExpr, YExpr, WExpr, HExpr);
			this.RaisePropertyChanged("CanSubsample");
			this.Issues = list;
			this.RaisePropertyChanged("Issues");
			return this.Issues.Count == 0 && flag;
		}
		catch (Exception)
		{
			return false;
		}
	}

	public override object Clone()
	{
		if (GetSwitchFilter() == null)
		{
			Logger.Warning("Where is SwitchFilter?");
			this.Items[0] = (ISequenceItem)new SwitchFilter(ProfileService, FilterWheelMediator);
		}
		ISequenceItem switchFilter = (ISequenceItem)((ICloneable)GetSwitchFilter()).Clone();
		TakeExposure takeExposure = (TakeExposure)((SequenceItem)GetTakeExposure()).Clone();
		LoopCondition loopCondition = (LoopCondition)((SequenceCondition)GetLoopCondition()).Clone();
		DitherAfterExposures ditherAfterExposures = GetDitherAfterExposures();
		if (ditherAfterExposures == null)
		{
			DitherAfterExposures val = (DitherAfterExposures)this.Triggers[0];
			if (val != null)
			{
				ditherAfterExposures = new DitherAfterExposures(GuiderMediator, ImageHistoryVM, ProfileService);
				ditherAfterExposures.AfterExpr.Expression = val.AfterExposures.ToString();
			}
		}
		else
		{
			ditherAfterExposures = (DitherAfterExposures)ditherAfterExposures.Clone();
		}
		return new SmartExposure(this, switchFilter, takeExposure, loopCondition, ditherAfterExposures);
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return ((SequenceItem)GetTakeExposure()).GetEstimatedDuration();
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
}
