using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.FlatDevice;
using NINA.Sequencer.Utility;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Training-aware flat capture (uses NINA's flat-training data to pick exposure time per filter).</summary>
[ExportMetadata("Name", "Trained Flat Exposure +")]
[ExportMetadata("Description", "Lbl_SequenceItem_FlatDevice_TrainedFlatExposure_Description")]
[ExportMetadata("Icon", "BrainBulbSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[Export(typeof(ISequenceContainer))]
[JsonObject(MemberSerialization.OptIn)]
public class TrainedFlatExposure : SequentialContainer, IImmutableContainer
{
	private IProfileService ProfileService;

	public IFilterWheelMediator FilterWheelMediator;

	private ICameraMediator cameraMediator;

	private bool keepPanelClosed;

	private InstructionErrorBehavior errorBehavior;

	private int attempts = 1;

	private List<string> iFilterNames = new List<string>();

	private string iFilterExpr = "";

	private int iFilter = -1;

	private CameraInfo cameraInfo;

	[JsonProperty]
	public Expr IterExpr { get; set; }

	[JsonProperty]
	public Expr FExpr { get; set; }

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

	[JsonProperty]
	public bool KeepPanelClosed
	{
		get
		{
			return keepPanelClosed;
		}
		set
		{
			keepPanelClosed = value;
			this.RaisePropertyChanged("KeepPanelClosed");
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

	[JsonProperty]
	public int IterationCount
	{
		get
		{
			return GetIterations().Iterations;
		}
		set
		{
			if (this.Items.Count != 0)
			{
				LoopCondition iterations = GetIterations();
				if (iterations != null)
				{
					iterations.Iterations = value;
				}
				this.RaisePropertyChanged("IterationCount");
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
			if (!CVFilter)
			{
				FExpr.Expression = "";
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

	public CameraInfo CameraInfo
	{
		get
		{
			return cameraInfo;
		}
		private set
		{
			cameraInfo = value;
			this.RaisePropertyChanged("CameraInfo");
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
	public TrainedFlatExposure(IProfileService profileService, ICameraMediator cameraMediator, IImagingMediator imagingMediator, IImageSaveMediator imageSaveMediator, IImageHistoryVM imageHistoryVM, IFilterWheelMediator filterWheelMediator, IFlatDeviceMediator flatDeviceMediator)
		: this(null, profileService, cameraMediator, new CloseCover(flatDeviceMediator), new ToggleLight(flatDeviceMediator)
		{
			OnOff = true
		}, new SwitchFilter(profileService, filterWheelMediator), new SetBrightness(flatDeviceMediator), new TakeExposure(profileService, cameraMediator, imagingMediator, imageSaveMediator, imageHistoryVM)
		{
			ImageType = "FLAT"
		}, new LoopCondition
		{
			Iterations = 1
		}, new ToggleLight(flatDeviceMediator)
		{
			OnOff = false
		}, new OpenCover(flatDeviceMediator), filterWheelMediator)
	{
		IterExpr = new Expr((ISequenceEntity)this, "", "Integer");
		FExpr = new Expr((ISequenceEntity)this, "", "Integer");
	}

	public TrainedFlatExposure(TrainedFlatExposure cloneMe, IProfileService profileService, ICameraMediator cameraMediator, CloseCover closeCover, ToggleLight toggleLightOn, SwitchFilter switchFilter, SetBrightness setBrightness, TakeExposure takeExposure, LoopCondition loopCondition, ToggleLight toggleLightOff, OpenCover openCover, IFilterWheelMediator filterWheelMediator)
	{
		ProfileService = profileService;
		FilterWheelMediator = filterWheelMediator;
		this.cameraMediator = cameraMediator;
		this.Add((ISequenceItem)closeCover);
		this.Add((ISequenceItem)toggleLightOn);
		this.Add((ISequenceItem)switchFilter);
		this.Add((ISequenceItem)setBrightness);
		SequentialContainer val = new SequentialContainer();
		val.Add((ISequenceCondition)loopCondition);
		val.Add((ISequenceItem)takeExposure);
		this.Add((ISequenceItem)val);
		this.Add((ISequenceItem)toggleLightOff);
		this.Add((ISequenceItem)openCover);
		this.IsExpanded = false;
		if (cloneMe != null)
		{
			this.CopyMetaData((SequenceItem)cloneMe);
			IterExpr = new Expr((ISequenceEntity)this, cloneMe.IterExpr.Expression, "Integer");
			IterExpr.Setter = SetIterationCount;
			IterExpr.Default = 1.0;
			FExpr = new Expr((ISequenceEntity)this, cloneMe.FExpr.Expression, "Integer");
			FExpr.Default = 0.0;
			FilterExpr = cloneMe.FilterExpr;
		}
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		this.Validate();
	}

	public CloseCover GetCloseCoverItem()
	{
		ISequenceItem obj = this.Items[0];
		return (obj as CloseCover);
	}

	public ToggleLight GetToggleLightOnItem()
	{
		ISequenceItem obj = this.Items[1];
		return (obj as ToggleLight);
	}

	public SwitchFilter GetSwitchFilterItem()
	{
		return this.Items[2] as SwitchFilter;
	}

	public SetBrightness GetSetBrightnessItem()
	{
		ISequenceItem obj = this.Items[3];
		return (obj as SetBrightness);
	}

	public SequentialContainer GetImagingContainer()
	{
		ISequenceItem obj = this.Items[4];
		return (obj as SequentialContainer);
	}

	public TakeExposure GetExposureItem()
	{
		ISequenceItem obj = this.Items[4];
		return ((SequenceContainer)((obj is SequentialContainer) ? obj : null)).Items[0] as TakeExposure;
	}

	public LoopCondition GetIterations()
	{
		ISequenceItem obj = this.Items[4];
		ISequenceCondition obj2 = ((IConditionable)((obj is IConditionable) ? obj : null)).Conditions[0];
		return (obj2 as LoopCondition);
	}

	public ToggleLight GetToggleLightOffItem()
	{
		ISequenceItem obj = this.Items[5];
		return (obj as ToggleLight);
	}

	public OpenCover GetOpenCoverItem()
	{
		ISequenceItem obj = this.Items[6];
		return (obj as OpenCover);
	}

	public override object Clone()
	{
		return new TrainedFlatExposure(this, ProfileService, cameraMediator, (CloseCover)((SequenceItem)GetCloseCoverItem()).Clone(), (ToggleLight)((SequenceItem)GetToggleLightOnItem()).Clone(), (SwitchFilter)((SequenceItem)GetSwitchFilterItem()).Clone(), (SetBrightness)((SequenceItem)GetSetBrightnessItem()).Clone(), (TakeExposure)((SequenceItem)GetExposureItem()).Clone(), (LoopCondition)((SequenceCondition)GetIterations()).Clone(), (ToggleLight)((SequenceItem)GetToggleLightOffItem()).Clone(), (OpenCover)((SequenceItem)GetOpenCoverItem()).Clone(), FilterWheelMediator)
		{
			KeepPanelClosed = KeepPanelClosed
		};
	}

	public void SetIterationCount(Expr expr)
	{
		IterationCount = (int)expr.Value;
	}

	private void SetFInfo()
	{
		SwitchFilter switchFilter = ((this.Items.Count == 0) ? null : GetSwitchFilterItem());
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
			switchFilter.FInfo = info.SelectedFilter;
		}
		else if (Filter < ((Collection<FilterInfo>)filterWheelFilters).Count)
		{
			switchFilter.FInfo = ((Collection<FilterInfo>)filterWheelFilters)[Filter];
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		LoopCondition iterations = GetIterations();
		if (iterations.CompletedIterations >= iterations.Iterations)
		{
			Logger.Warning($"The Trained Flat Exposure progress is already complete ({iterations.CompletedIterations}/{iterations.Iterations}). The instruction will be skipped");
			throw new SequenceItemSkippedException($"The Trained Flat Exposure progress is already complete ({iterations.CompletedIterations}/{iterations.Iterations}). The instruction will be skipped");
		}
		if (CVFilter)
		{
			FilterExpr = FilterExpr;
		}
		FilterInfo val = (this.Items[2] as SwitchFilter)?.FInfo;
		ISequenceItem obj = this.Items[4];
		TakeExposure takeExposure = ((SequenceContainer)((obj is SequentialContainer) ? obj : null)).Items[0] as TakeExposure;
		BinningMode binning = takeExposure.Binning;
		int num = ((takeExposure.Gain == -1) ? (ProfileService.ActiveProfile.CameraSettings.Gain ?? (-1)) : takeExposure.Gain);
		int num2 = ((takeExposure.Offset == -1) ? (ProfileService.ActiveProfile.CameraSettings.Offset ?? (-1)) : takeExposure.Offset);
		TrainedFlatExposureSetting trainedFlatExposureSetting = ProfileService.ActiveProfile.FlatDeviceSettings.GetTrainedFlatExposureSetting((val != null) ? new short?(val.Position) : ((short?)null), binning, num, num2);
		if (trainedFlatExposureSetting == null)
		{
			throw new SequenceEntityFailedException("No trained exposure found for this dark flat, filter = " + ((object)val)?.ToString() + ", gain = " + num + ", offset = " + num2);
		}
		GetSetBrightnessItem().Brightness = trainedFlatExposureSetting.Brightness;
		takeExposure.ExposureTime = trainedFlatExposureSetting.Time;
		takeExposure.ExposureTimeExpr = trainedFlatExposureSetting.Time.ToString();
		if (KeepPanelClosed)
		{
			((SequenceItem)GetOpenCoverItem()).Skip();
		}
		else
		{
			((SequenceItem)GetOpenCoverItem()).ResetProgress();
		}
		CloseCover closeCoverItem = GetCloseCoverItem();
		if (!closeCoverItem.Validate())
		{
			closeCoverItem.Skip();
		}
		OpenCover openCoverItem = GetOpenCoverItem();
		if (!openCoverItem.Validate())
		{
			openCoverItem.Skip();
		}
		ToggleLight toggleLightOnItem = GetToggleLightOnItem();
		if (!toggleLightOnItem.Validate())
		{
			toggleLightOnItem.Skip();
			((SequenceItem)GetSetBrightnessItem()).Skip();
		}
		ToggleLight toggleLightOffItem = GetToggleLightOffItem();
		if (!toggleLightOffItem.Validate())
		{
			toggleLightOffItem.Skip();
		}
		return this.Execute(progress, token);
	}

	public override bool Validate()
	{
		SwitchFilter switchFilterItem = GetSwitchFilterItem();
		TakeExposure exposureItem = GetExposureItem();
		exposureItem.ValidateExposureTime = false;
		SetBrightness setBrightnessItem = GetSetBrightnessItem();
		bool flag = exposureItem.Validate() && setBrightnessItem.Validate();
		flag = switchFilterItem != null && flag && switchFilterItem.Validate();
		List<string> list = new List<string>();
		if (flag)
		{
			FilterInfo val = switchFilterItem?.FInfo;
			BinningMode binning = exposureItem.Binning;
			int num = ((exposureItem.Gain == -1) ? (ProfileService.ActiveProfile.CameraSettings.Gain ?? (-1)) : exposureItem.Gain);
			int num2 = ((exposureItem.Offset == -1) ? (ProfileService.ActiveProfile.CameraSettings.Offset ?? (-1)) : exposureItem.Offset);
			if (ProfileService.ActiveProfile.FlatDeviceSettings.GetTrainedFlatExposureSetting((val != null) ? new short?(val.Position) : ((short?)null), binning, num, num2) == null)
			{
				list.Add(string.Format(Loc.Instance["Lbl_SequenceItem_Validation_FlatDeviceTrainedExposureNotFound"], (val != null) ? val.Name : null, num, (binning != null) ? binning.Name : null));
				flag = false;
			}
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
		IList<string> list2 = new List<string>();
		if (switchFilterItem != null)
		{
			list2 = switchFilterItem.Issues;
		}
		Expr.AddExprIssues(list2, IterExpr, FExpr);
		this.Issues = list.Concat(exposureItem.Issues).Concat(list2).Concat(setBrightnessItem.Issues)
			.Distinct()
			.ToList();
		this.RaisePropertyChanged("Issues");
		return flag;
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
