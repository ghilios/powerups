using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Equipment.Model;
using NINA.Image.ImageData;
using NINA.Image.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Namotion.Reflection;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Powerups-enhanced replacement for NINA's Take Exposure — exposure time, gain, offset are expressions.</summary>
[ExportMetadata("Name", "Take Exposure +")]
[ExportMetadata("Description", "Lbl_SequenceItem_Imaging_TakeExposure_Description")]
[ExportMetadata("Icon", "CameraSVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class TakeExposure : SequenceItem, IExposureItem, ISequenceItem, ISequenceEntity, ICloneable, IDroppable, ISequenceHasChanged, IValidatable
{
	private ICameraMediator cameraMediator;

	private IImagingMediator imagingMediator;

	private IImageSaveMediator imageSaveMediator;

	private IImageHistoryVM imageHistoryVM;

	private IProfileService profileService;

	private Task imageProcessingTask;

	private IList<string> issues = new List<string>();

	private BinningMode binning;

	private string imageType;

	private int exposureCount;

	private CameraInfo cameraInfo;

	private ObservableCollection<string> _imageTypes;

	private double roi = 100.0;

	private bool roiType = true;

	public static double LastExposureTIme = 0.0;

	public static double LastImageProcessTime = 0.0;

	private static object LastImageLock = new object();

	private static Symbol.Keys iLastImageResult;

	[JsonProperty]
	public Expr EExpr { get; set; }

	[JsonProperty]
	public Expr GExpr { get; set; }

	[JsonProperty]
	public Expr OExpr { get; set; }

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
	public string ExposureTimeExpr
	{
		get
		{
			return null;
		}
		set
		{
			EExpr.Expression = value;
		}
	}

	[JsonProperty]
	public string GainExpr
	{
		get
		{
			return null;
		}
		set
		{
			GExpr.Expression = value;
		}
	}

	[JsonProperty]
	public string OffsetExpr
	{
		get
		{
			return null;
		}
		set
		{
			OExpr.Expression = value;
		}
	}

	public bool CanSubsample { get; set; }

	[JsonProperty]
	public BinningMode Binning
	{
		get
		{
			return binning;
		}
		set
		{
			binning = value;
			this.RaisePropertyChanged("Binning");
		}
	}

	[JsonProperty]
	public string ImageType
	{
		get
		{
			return imageType;
		}
		set
		{
			imageType = value;
			this.RaisePropertyChanged("ImageType");
		}
	}

	[JsonProperty]
	public int ExposureCount
	{
		get
		{
			return exposureCount;
		}
		set
		{
			exposureCount = value;
			this.RaisePropertyChanged("ExposureCount");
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

	public ObservableCollection<string> ImageTypes
	{
		get
		{
			if (_imageTypes == null)
			{
				_imageTypes = new ObservableCollection<string>();
				FieldInfo[] fields = typeof(CaptureSequence.ImageTypes).GetFields(BindingFlags.Static | BindingFlags.Public);
				for (int i = 0; i < fields.Length; i++)
				{
					object value = fields[i].GetValue(null);
					_imageTypes.Add(value.ToString());
				}
			}
			return _imageTypes;
		}
		set
		{
			_imageTypes = value;
			this.RaisePropertyChanged("ImageTypes");
		}
	}

	[JsonProperty]
	public double ROI
	{
		get
		{
			return roi;
		}
		set
		{
			if (value <= 0.0)
			{
				value = 100.0;
			}
			if (value > 100.0)
			{
				value = 100.0;
			}
			roi = value;
			this.RaisePropertyChanged("ROI");
		}
	}

	public bool ROIType
	{
		get
		{
			return roiType;
		}
		set
		{
			roiType = value;
			this.RaisePropertyChanged("ROIType");
		}
	}

	public bool ValidateExposureTime { get; set; } = true;

	public static Symbol.Keys LastImageResults
	{
		get
		{
			lock (Symbol.SYMBOL_LOCK)
			{
				return iLastImageResult;
			}
		}
		set
		{
			iLastImageResult = value;
		}
	}

	public double ExposureTime
	{
		get
		{
			return EExpr.Value;
		}
		set
		{
		}
	}

	public int Gain
	{
		get
		{
			return (int)GExpr.Value;
		}
		set
		{
		}
	}

	public int Offset
	{
		get
		{
			return (int)OExpr.Value;
		}
		set
		{
		}
	}

	[ImportingConstructor]
	public TakeExposure(IProfileService profileService, ICameraMediator cameraMediator, IImagingMediator imagingMediator, IImageSaveMediator imageSaveMediator, IImageHistoryVM imageHistoryVM)
	{
		ImageType = "LIGHT";
		this.cameraMediator = cameraMediator;
		this.imagingMediator = imagingMediator;
		this.imageSaveMediator = imageSaveMediator;
		this.imageHistoryVM = imageHistoryVM;
		this.profileService = profileService;
		CameraInfo = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)this.cameraMediator).GetInfo();
		EExpr = new Expr((ISequenceEntity)this);
		GExpr = new Expr((ISequenceEntity)this, "", "Integer");
		OExpr = new Expr((ISequenceEntity)this, "", "Integer");
	}

	private TakeExposure(TakeExposure cloneMe)
		: this(cloneMe.profileService, cloneMe.cameraMediator, cloneMe.imagingMediator, cloneMe.imageSaveMediator, cloneMe.imageHistoryVM)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
		GExpr = new Expr((ISequenceEntity)this, cloneMe.GExpr.Expression, "Integer", ValidateGain);
		OExpr = new Expr((ISequenceEntity)this, cloneMe.OExpr.Expression, "Integer", ValidateOffset);
		EExpr = new Expr((ISequenceEntity)this, cloneMe.EExpr.Expression);
		EExpr.Default = 0.0;
	}

	public override object Clone()
	{
		TakeExposure takeExposure = new TakeExposure(this)
		{
			ExposureCount = 0,
			Binning = Binning,
			ImageType = ImageType
		};
		if (takeExposure.Binning == null)
		{
			takeExposure.Binning = new BinningMode((short)1, (short)1);
		}
		return takeExposure;
	}

	public string ValidateOffset(double offset)
	{
		return iValidateOffset(offset, new List<string>());
	}

	public string iValidateOffset(double gain, List<string> i)
	{
		int count = i.Count;
		CameraInfo = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)cameraMediator).GetInfo();
		if (!((DeviceInfo)CameraInfo).Connected)
		{
			i.Add(Loc.Instance["LblCameraNotConnected"]);
		}
		else if (OExpr.Value < 0.0)
		{
			i.Add("Offset cannot be less than 0");
		}
		else if (CameraInfo.CanSetOffset && OExpr.Value > -1.0 && ((OExpr.Value < (double)CameraInfo.OffsetMin) | (OExpr.Value > (double)CameraInfo.OffsetMax)))
		{
			i.Add(string.Format(Loc.Instance["Lbl_SequenceItem_Imaging_TakeExposure_Validation_Offset"], CameraInfo.OffsetMin, CameraInfo.OffsetMax, OExpr.Value));
		}
		if (count == i.Count)
		{
			return string.Empty;
		}
		return i[count];
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		int num = ExposureCount;
		IDeepSkyObjectContainer dsoContainer = RetrieveTarget(this.Parent);
		DeepSkyObjectContainer specificDSOContainer = (dsoContainer as DeepSkyObjectContainer);
		if (specificDSOContainer != null)
		{
			ExposureInfo orCreateExposureCountForItemAndCurrentFilter = specificDSOContainer.GetOrCreateExposureCountForItemAndCurrentFilter((IExposureItem)this, 1.0);
			num = ((orCreateExposureCountForItemAndCurrentFilter != null) ? orCreateExposureCountForItemAndCurrentFilter.Count : ExposureCount);
		}
		CameraInfo info = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)cameraMediator).GetInfo();
		bool flag = info.CanSubSample && this.Parent is SmartSubframeExposure && ((SmartSubframeExposure)this.Parent).ROIOption != "None";
		ObservableRectangle val = null;
		if (flag)
		{
			if (ROIType)
			{
				if (ROI < 100.0)
				{
					double num2 = ROI / 100.0;
					double num3 = (double)info.XSize / 2.0;
					double num4 = (double)info.YSize / 2.0;
					double num5 = (double)info.XSize * num2;
					double num6 = (double)info.YSize * num2;
					double num7 = num3 - num5 / 2.0;
					double num8 = num4 - num6 / 2.0;
					val = new ObservableRectangle(num7, num8, num5, num6);
				}
				else
				{
					flag = false;
				}
			}
			else
			{
				SmartSubframeExposure smartSubframeExposure = (SmartSubframeExposure)this.Parent;
				val = new ObservableRectangle(smartSubframeExposure.XExpr.Value, smartSubframeExposure.YExpr.Value, smartSubframeExposure.WExpr.Value, smartSubframeExposure.HExpr.Value);
			}
		}
		CaptureSequence val2 = new CaptureSequence
		{
			ExposureTime = ExposureTime,
			Binning = Binning,
			Gain = Gain,
			Offset = Offset,
			ImageType = ImageType,
			ProgressExposureCount = num,
			TotalExposureCount = num + 1,
			EnableSubSample = flag,
			SubSambleRectangle = val
		};
		if (val != null)
		{
			Logger.Info("EnableSubSample = " + val2.EnableSubSample + "; ROIType = " + ROIType + "; rect = " + val2.SubSambleRectangle.Width + ", " + val2.SubSambleRectangle.Height);
		}
		IExposureData exposureData = await imagingMediator.CaptureImage(val2, token, progress, "");
		LastExposureTIme = (DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds;
		new PrepareImageParameters((bool?)null, (bool?)false);
		if (IsLightSequence())
		{
			imageHistoryVM.Add(exposureData.MetaData.Image.Id, ImageType);
		}
		if (imageProcessingTask != null)
		{
			await imageProcessingTask;
		}
		imageProcessingTask = ProcessImageData(dsoContainer, exposureData, progress, token);
		if (specificDSOContainer != null)
		{
			specificDSOContainer.IncrementExposureCountForItemAndCurrentFilter((IExposureItem)this, 1);
		}
		ExposureCount++;
	}

	private async Task ProcessImageData(IDeepSkyObjectContainer dsoContainer, IExposureData exposureData, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		_ = 2;
		try
		{
			PrepareImageParameters imageParams = new PrepareImageParameters((bool?)null, (bool?)false);
			if (IsLightSequence())
			{
				imageParams = new PrepareImageParameters((bool?)true, (bool?)true);
			}
			IImageData imageData = await exposureData.ToImageData(progress, token);
			if (imageData.Properties != null)
			{
				Logger.Info("Processed image: Width = " + imageData.Properties.Width + ", Height = " + imageData.Properties.Height);
			}
			Task<IRenderedImage> prepareTask = imagingMediator.PrepareImage(imageData, imageParams, token);
			if (IsLightSequence())
			{
				IImageHistoryVM val = imageHistoryVM;
				int id = imageData.MetaData.Image.Id;
				val.PopulateStatistics(id, await imageData.Statistics);
			}
			if (dsoContainer != null)
			{
				InputTarget target = dsoContainer.Target;
				if (target != null)
				{
					imageData.MetaData.Target.Name = target.DeepSkyObject.NameAsAscii;
					imageData.MetaData.Target.Coordinates = target.InputCoordinates.Coordinates;
					imageData.MetaData.Target.PositionAngle = target.PositionAngle;
				}
			}
			ISequenceContainer parent = this.Parent;
			while (parent != null && !(parent is SequenceRootContainer))
			{
				parent = ((IDroppable)parent).Parent;
			}
			SequenceRootContainer val2 = (parent as SequenceRootContainer);
			if (val2 != null)
			{
				imageData.MetaData.Sequence.Title = val2.SequenceTitle;
			}
			await imageSaveMediator.Enqueue(imageData, prepareTask, progress, token);
		}
		catch (Exception ex)
		{
			Logger.Error(ex);
		}
	}

	private bool IsLightSequence()
	{
		if (!(ImageType == "SNAPSHOT"))
		{
			return ImageType == "LIGHT";
		}
		return true;
	}

	public override void AfterParentChanged()
	{
		this.AfterParentChanged();
		Validate();
	}

	private IDeepSkyObjectContainer RetrieveTarget(ISequenceContainer parent)
	{
		if (parent != null)
		{
			IDeepSkyObjectContainer val = (parent as IDeepSkyObjectContainer);
			if (val != null && !(val is IfContainer))
			{
				return val;
			}
			return RetrieveTarget(((IDroppable)parent).Parent);
		}
		return null;
	}

	private static void AddOptionalResult(Symbol.Keys results, StarDetectionAnalysis a, string name)
	{
		if (ObjectExtensions.HasProperty((object)a, name) && ((object)a).GetType().GetProperty(name).GetValue(a, null) is double value)
		{
			results.Add("Image_" + name, Math.Round(value, 2));
		}
	}

	public static void ProcessResults(object sender, ImagePreparedEventArgs e)
	{
		lock (Symbol.SYMBOL_LOCK)
		{
			LastImageProcessTime = (DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalSeconds;
			StarDetectionAnalysis val = (StarDetectionAnalysis)e.RenderedImage.RawImageData.StarDetectionAnalysis;
			if (double.IsNaN(val.HFR))
			{
				val.HFR = 0.0;
			}
			double num = 0.0;
			RMS recordedRMS = e.RenderedImage.RawImageData.MetaData.Image.RecordedRMS;
			if (recordedRMS != null)
			{
				num = recordedRMS.Total;
			}
			IImageStatistics result = e.RenderedImage.RawImageData.Statistics.Task.Result;
			Symbol.Keys obj = new Symbol.Keys
			{
				{
					"Image_HFR",
					Math.Round(val.HFR, 3)
				},
				{ "Image_StarCount", val.DetectedStars },
				{
					"Image_Id",
					e.RenderedImage.RawImageData.MetaData.Image.Id
				},
				{
					"Image_ExposureTime",
					e.RenderedImage.RawImageData.MetaData.Image.ExposureTime
				},
				{ "Image_MeanADU", result.Mean },
				{ "Image_RMS", num },
				{
					"Image_Type",
					e.RenderedImage.RawImageData.MetaData.Image.ImageType
				},
				{
					"Image_Gain",
					e.RenderedImage.RawImageData.MetaData.Camera.Gain
				},
				{
					"Image_Offset",
					e.RenderedImage.RawImageData.MetaData.Camera.Offset
				}
			};
			AddOptionalResult(obj, val, "Eccentricity");
			AddOptionalResult(obj, val, "FWHM");
			LastImageResults = obj;
			Symbol.UpdateSwitchWeatherData();
		}
	}

	public void ValidateGain(Expr expr)
	{
		CameraInfo = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)cameraMediator).GetInfo();
		if (expr.Value < -1.0)
		{
			expr.Error = "Cannot be less than -1";
		}
		else if (CameraInfo.CanSetGain && expr.Value > -1.0 && (expr.Value < (double)CameraInfo.GainMin || expr.Value > (double)CameraInfo.GainMax))
		{
			expr.Error = $"Must be between {CameraInfo.GainMin} and {CameraInfo.GainMax}";
		}
	}

	public void ValidateOffset(Expr expr)
	{
		CameraInfo = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)cameraMediator).GetInfo();
		if (expr.Value < 0.0)
		{
			expr.Error = "Cannot be less than 0";
		}
		else if (CameraInfo.CanSetGain && expr.Value > -1.0 && (expr.Value < (double)CameraInfo.GainMin || expr.Value > (double)CameraInfo.GainMax))
		{
			expr.Error = $"Must be between {CameraInfo.OffsetMin} and {CameraInfo.OffsetMax}";
		}
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		CameraInfo = ((IDeviceMediator<ICameraVM, ICameraConsumer, CameraInfo>)(object)cameraMediator).GetInfo();
		bool canSubsample = true;
		if (!((DeviceInfo)CameraInfo).Connected)
		{
			list.Add(Loc.Instance["LblCameraNotConnected"]);
		}
		else
		{
			if (CameraInfo.CanSetGain && GExpr.Value != -1.0 && (GExpr.Value < (double)CameraInfo.GainMin || GExpr.Value > (double)CameraInfo.GainMax))
			{
				list.Add(string.Format(Loc.Instance["Lbl_SequenceItem_Imaging_TakeExposure_Validation_Gain"], CameraInfo.GainMin, CameraInfo.GainMax, GExpr.Value));
			}
			if (CameraInfo.CanSetOffset && OExpr.Value != -1.0 && (OExpr.Value < (double)CameraInfo.OffsetMin || OExpr.Value > (double)CameraInfo.OffsetMax))
			{
				list.Add(string.Format(Loc.Instance["Lbl_SequenceItem_Imaging_TakeExposure_Validation_Offset"], CameraInfo.OffsetMin, CameraInfo.OffsetMax, OExpr.Value));
			}
			if (ValidateExposureTime)
			{
				string expression = EExpr.Expression;
				if (expression != null && expression.Length == 0)
				{
					list.Add("There must be an exposure time set");
				}
			}
			if (!CameraInfo.CanSubSample)
			{
				canSubsample = false;
			}
		}
		CanSubsample = canSubsample;
		this.RaisePropertyChanged("CanSubsample");
		IImageFileSettings imageFileSettings = profileService.ActiveProfile.ImageFileSettings;
		if (string.IsNullOrWhiteSpace(imageFileSettings.FilePath))
		{
			list.Add(Loc.Instance["Lbl_SequenceItem_Imaging_TakeExposure_Validation_FilePathEmpty"]);
		}
		else if (!Directory.Exists(imageFileSettings.FilePath))
		{
			list.Add(Loc.Instance["Lbl_SequenceItem_Imaging_TakeExposure_Validation_FilePathInvalid"]);
		}
		if (GExpr.Default != (double)CameraInfo.DefaultGain)
		{
			GExpr.Default = CameraInfo.DefaultGain;
		}
		if (OExpr.Default != (double)CameraInfo.DefaultOffset)
		{
			OExpr.Default = CameraInfo.DefaultOffset;
		}
		Expr.AddExprIssues(list, GExpr, OExpr, EExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override void ResetProgress()
	{
		this.ResetProgress();
	}

	public override TimeSpan GetEstimatedDuration()
	{
		return TimeSpan.FromSeconds(EExpr.Value);
	}

	public override string ToString()
	{
		double value = ((GExpr.Value == -1.0) ? ((double)CameraInfo.DefaultGain) : GExpr.Value);
		double value2 = ((OExpr.Value == -1.0) ? ((double)CameraInfo.DefaultOffset) : OExpr.Value);
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(71, 7);
		defaultInterpolatedStringHandler.AppendLiteral("Category: ");
		defaultInterpolatedStringHandler.AppendFormatted(this.Category);
		defaultInterpolatedStringHandler.AppendLiteral(", Item: ");
		defaultInterpolatedStringHandler.AppendFormatted("TakeExposure");
		defaultInterpolatedStringHandler.AppendLiteral(", ExposureTime ");
		defaultInterpolatedStringHandler.AppendFormatted(EExpr.Value);
		defaultInterpolatedStringHandler.AppendLiteral(", Gain ");
		defaultInterpolatedStringHandler.AppendFormatted(value);
		defaultInterpolatedStringHandler.AppendLiteral(", Offset ");
		defaultInterpolatedStringHandler.AppendFormatted(value2);
		defaultInterpolatedStringHandler.AppendLiteral(", ImageType ");
		defaultInterpolatedStringHandler.AppendFormatted(ImageType);
		defaultInterpolatedStringHandler.AppendLiteral(", Binning ");
		BinningMode obj = Binning;
		defaultInterpolatedStringHandler.AppendFormatted(((obj != null) ? obj.Name : null) ?? "1x1");
		return defaultInterpolatedStringHandler.ToStringAndClear();
	}
}
