using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using NINA.Core.Model;
using NINA.Core.Utility.WindowService;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.PlateSolving.Interfaces;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Autofocus;
using NINA.Sequencer.Trigger;
using NINA.WPF.Base.Interfaces;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Trigger that runs autofocus when a configurable HFR threshold or temperature delta is exceeded.</summary>
[ExportMetadata("Name", "Autofocus Trigger")]
[ExportMetadata("Description", "This trigger will run an Autofocus operation after the currently running instruction finishes.")]
[ExportMetadata("Icon", "AutoFocusSVG")]
[ExportMetadata("Category", "Powerups (Misc)")]
[Export(typeof(ISequenceTrigger))]
[JsonObject(MemberSerialization.OptIn)]
public class AutofocusTrigger : SequenceTrigger
{
	protected IProfileService profileService;

	protected ITelescopeMediator telescopeMediator;

	protected IApplicationStatusMediator applicationStatusMediator;

	protected ICameraMediator cameraMediator;

	protected IFocuserMediator focuserMediator;

	protected IMeridianFlipVMFactory meridianFlipVMFactory;

	protected IGuiderMediator guiderMediator;

	protected IImageHistoryVM history;

	protected IFilterWheelMediator filterWheelMediator;

	protected IAutoFocusVMFactory autoFocusVMFactory;

	protected IDomeMediator domeMediator;

	protected IDomeFollower domeFollower;

	protected IPlateSolverFactory plateSolverFactory;

	protected IWindowServiceFactory windowServiceFactory;

	protected IImagingMediator imagingMediator;

	private GeometryGroup HourglassIcon = (GeometryGroup)Application.Current.Resources["HourglassSVG"];

	private GeometryGroup CameraIcon = (GeometryGroup)Application.Current.Resources["CameraSVG"];

	private Random random = new Random();

	public bool InFlight { get; set; }

	[ImportingConstructor]
	public AutofocusTrigger(IProfileService profileService, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator, IFocuserMediator focuserMediator, IApplicationStatusMediator applicationStatusMediator, IMeridianFlipVMFactory meridianFlipVMFactory, IGuiderMediator guiderMediator, IImageHistoryVM history, IFilterWheelMediator filterWheelMediator, IAutoFocusVMFactory autoFocusVMFactory, IDomeMediator domeMediator, IDomeFollower domeFollower, IPlateSolverFactory plateSolverFactory, IWindowServiceFactory windowServiceFactory, IImagingMediator imagingMediator)
	{
		this.profileService = profileService;
		this.telescopeMediator = telescopeMediator;
		this.applicationStatusMediator = applicationStatusMediator;
		this.cameraMediator = cameraMediator;
		this.focuserMediator = focuserMediator;
		this.meridianFlipVMFactory = meridianFlipVMFactory;
		this.guiderMediator = guiderMediator;
		this.history = history;
		this.filterWheelMediator = filterWheelMediator;
		this.autoFocusVMFactory = autoFocusVMFactory;
		this.domeMediator = domeMediator;
		this.domeFollower = domeFollower;
		this.plateSolverFactory = plateSolverFactory;
		this.windowServiceFactory = windowServiceFactory;
		this.imagingMediator = imagingMediator;
		this.Name = this.Name;
		this.Icon = this.Icon;
		AddItem(this.TriggerRunner, (ISequenceItem)new RunAutofocus(profileService, history, cameraMediator, filterWheelMediator, focuserMediator, autoFocusVMFactory)
		{
			Name = "Run Autofocus",
			Icon = CameraIcon
		});
	}

	private void AddItem(SequentialContainer runner, ISequenceItem item)
	{
		runner.Items.Add(item);
		((IDroppable)item).AttachNewParent((ISequenceContainer)runner);
	}

	private AutofocusTrigger(AutofocusTrigger copyMe)
	{
		this.CopyMetaData((SequenceTrigger)copyMe);
		this.Name = copyMe.Name;
		this.Icon = copyMe.Icon;
		this.TriggerRunner = (SequentialContainer)((SequenceItem)copyMe.TriggerRunner).Clone();
	}

	public override object Clone()
	{
		return new AutofocusTrigger(this);
	}

	public override async Task Execute(ISequenceContainer context, IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		InFlight = true;
		await ((SequenceItem)this.TriggerRunner).Run(progress, token);
	}

	public override bool ShouldTrigger(ISequenceItem previousItem, ISequenceItem nextItem)
	{
		return !InFlight;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: InterruptTrigger";
	}
}
