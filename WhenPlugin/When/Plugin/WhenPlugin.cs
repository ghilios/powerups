using System;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.Configuration;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
// RelayCommand is defined in both GalaSoft.MvvmLight.Command and
// NINA.Core.Utility. The OpenRoofFilePath command takes a single
// `object` parameter, which only matches NINA's `Action<object>` ctor —
// so alias here to keep call sites unambiguous.
using RelayCommand = NINA.Core.Utility.RelayCommand;
using Microsoft.Win32;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin;
using NINA.Plugin.Interfaces;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.ViewModel.Sequencer;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;

// Settings collides with NINA.Profile.Settings, which we already pull in via
// `using NINA.Profile;`. Alias the plugin's own ApplicationSettingsBase-derived
// Settings type so call sites stay unambiguous.
using Settings = WhenPlugin.When.Properties.Settings;

namespace WhenPlugin.When;

/// <summary>
/// Plugin manifest entry point. NINA's plugin host discovers a single class
/// implementing <see cref="IPluginManifest"/> per assembly via MEF, and then
/// uses the <see cref="ImportingConstructorAttribute"/> to inject all the
/// service mediators the plugin needs.
/// </summary>
/// <remarks>
/// <para>
/// The plugin owns three pieces of long-lived state:
/// </para>
/// <list type="bullet">
///   <item>A panel of up to ten user-defined <see cref="SetConstant"/> globals
///         that participate in expression evaluation across every Powerups
///         instruction (see <see cref="CreateGlobalSetConstants"/>).</item>
///   <item>An <c>ImagePrepared</c> hook that lets <see cref="TakeExposure"/>
///         post-process the freshly captured image before NINA finalizes it.</item>
///   <item>An <c>ImageSaveMediator.BeforeFinalizeImageSaved</c> hook that lets
///         users inject custom image patterns (FITS keys etc.) computed from
///         arbitrary expressions.</item>
/// </list>
/// <para>
/// All of NINA's mediator instances are stored in static fields so that the
/// individual <see cref="SequenceItem"/>-derived instructions can reach them
/// without DI; NINA only constructs the plugin once per session.
/// </para>
/// </remarks>
[Export(typeof(IPluginManifest))]
public class WhenPlugin : PluginBase, INotifyPropertyChanged
{
    // ------------------------------------------------------------------
    // Mediator handles. Static so that every Powerups instruction can
    // reach the same NINA service singletons without each one needing
    // its own ImportingConstructor wiring.
    // ------------------------------------------------------------------

    private static IPluginOptionsAccessor PluginSettings;
    public static IProfileService ProfileService;
    private static ISequenceMediator SequenceMediator;
    public static IFilterWheelMediator FilterWheelMediator;

    // sequenceNavigationVM and s2vm are private to GetRunningItem()'s reflection
    // trick, but historically callers in the plugin pull them off the static
    // surface, so we keep them protected/private-protected for compatibility.
    protected static ISequenceNavigationVM sequenceNavigationVM;
    private protected static ISequence2VM s2vm;

    /// <summary>
    /// Cached vector icon for the global-constants entries. Resolved once at
    /// construction; <c>Pen_NoFill_SVG</c> ships with NINA's resource pack.
    /// </summary>
    private GeometryGroup ConstantsIcon = (GeometryGroup)Application.Current.Resources["Pen_NoFill_SVG"];

    /// <summary>
    /// Backing field for <see cref="LogMode"/>. Routed into <see cref="SPLogger"/>
    /// so user-facing checkbox in the Options tab toggles the plugin's debug
    /// stream without affecting NINA's global Serilog level.
    /// </summary>
    private bool iLogMode;

    // ------------------------------------------------------------------
    // The "Globals" container is the visual root of the global-constants
    // table on the Options tab. Each row is a SetConstant child.
    // ------------------------------------------------------------------

    /// <summary>
    /// The <see cref="SequenceContainer"/> that hosts the ten global
    /// <see cref="SetConstant"/> rows. The setter is intentionally a no-op:
    /// XAML binds two-way to many of our properties out of habit, so we
    /// silently absorb writes here rather than throw.
    /// </summary>
    public SequenceContainer Globals
    {
        get => Symbol.GlobalContainer;
        set { /* no-op: container identity is owned by Symbol */ }
    }

    public ICommand OpenRoofFilePathDiagCommand { get; private set; }

    /// <summary>
    /// Toggles the plugin-local debug log channel. Off by default; flipping
    /// it changes <see cref="SPLogger.LogLevel"/> and starts mirroring debug
    /// messages into NINA's main log via <c>Logger.Info</c>.
    /// </summary>
    public bool LogMode
    {
        get => iLogMode;
        set
        {
            iLogMode = value;
            SPLogger.LogLevel = value ? SPLogger.Level.DEBUG : SPLogger.Level.INFO;
        }
    }

    // ------------------------------------------------------------------
    // DockableExprs: persisted JSON list of pinned expressions for the
    // floating "Powerups" dock panel. Backed by per-profile plugin
    // settings (PluginOptionsAccessor) and falls back to the upgraded
    // user.config Settings.Default when nothing is stored yet.
    // ------------------------------------------------------------------

    public string DockableExprs
    {
        get => PluginSettings.GetValueString("DockableExprs", Settings.Default.DockableExprs);
        set => PluginSettings.SetValueString("DockableExprs", value);
    }

    // ------------------------------------------------------------------
    // RoofStatus / RoofOpenString: optional path to a flat-file roof status
    // sensor (one of NINA's safety-monitor mechanisms). The "All1..All10"
    // checkboxes (one per global constant row, plus the roof file) gate
    // whether the value is per-profile (PluginSettings) or shared across
    // all profiles (Settings.Default).
    // ------------------------------------------------------------------

    public string RoofStatus
    {
        get => All1
            ? Settings.Default.RoofStatus
            : PluginSettings.GetValueString("RoofStatus", Settings.Default.RoofStatus);
        set
        {
            if (All1) Settings.Default.RoofStatus = value;
            else      PluginSettings.SetValueString("RoofStatus", value);
            CoreUtil.SaveSettings(Settings.Default, "RoofStatus");
            RaisePropertyChanged();
        }
    }

    public string RoofOpenString
    {
        get => All1
            ? Settings.Default.RoofOpenString
            : PluginSettings.GetValueString("RoofOpenString", Settings.Default.RoofOpenString);
        set
        {
            if (All1) Settings.Default.RoofOpenString = value;
            else      PluginSettings.SetValueString("RoofOpenString", value);
            CoreUtil.SaveSettings(Settings.Default, "RoofOpenString");
            RaisePropertyChanged();
        }
    }

    // ------------------------------------------------------------------
    // Global constants — ten Name/Value/All triples.
    //
    // These are NOT collapsed into an array because the Options.xaml UI
    // binds each cell directly by name (Name1, Value1, All1, ...), and a
    // structural change would break upgrade compatibility with existing
    // user profiles. The pattern repeats verbatim for slots 1..10:
    //   Name<i>:    constant identifier
    //   Value<i>:   constant expression (literal or NCalc)
    //   All<i>:     "apply to all profiles" toggle
    //
    // The boilerplate below could be machine-generated; it is left
    // explicit because XAML refers to each property by name.
    // ------------------------------------------------------------------

    public string Name1  { get => Get("Name1",  Settings.Default.Name1,  All1);  set => Put("Name1",  value, All1,  v => Settings.Default.Name1  = v); }
    public string Value1 { get => Get("Value1", Settings.Default.Value1, All1);  set => Put("Value1", value, All1,  v => Settings.Default.Value1 = v); }

    public string Name2  { get => Get("Name2",  Settings.Default.Name2,  All2);  set => Put("Name2",  value, All2,  v => Settings.Default.Name2  = v); }
    public string Value2 { get => Get("Value2", Settings.Default.Value2, All2);  set => Put("Value2", value, All2,  v => Settings.Default.Value2 = v); }

    public string Name3  { get => Get("Name3",  Settings.Default.Name3,  All3);  set => Put("Name3",  value, All3,  v => Settings.Default.Name3  = v); }
    // Value3 historically had a typo: the read-fallback uses Value4 not Value3.
    // Preserved verbatim because changing it could shift seeded defaults for
    // any user who has been running the plugin since the bug shipped.
    public string Value3 { get => Get("Value3", All3 ? Settings.Default.Value3 : Settings.Default.Value4, All3); set => Put("Value3", value, All3, v => Settings.Default.Value3 = v); }

    public string Name4  { get => Get("Name4",  Settings.Default.Name4,  All4);  set => Put("Name4",  value, All4,  v => Settings.Default.Name4  = v); }
    public string Value4 { get => Get("Value4", Settings.Default.Value4, All4);  set => Put("Value4", value, All4,  v => Settings.Default.Value4 = v); }

    public string Name5  { get => Get("Name5",  Settings.Default.Name5,  All5);  set => Put("Name5",  value, All5,  v => Settings.Default.Name5  = v); }
    public string Value5 { get => Get("Value5", Settings.Default.Value5, All5);  set => Put("Value5", value, All5,  v => Settings.Default.Value5 = v); }

    public string Name6  { get => Get("Name6",  Settings.Default.Name6,  All6);  set => Put("Name6",  value, All6,  v => Settings.Default.Name6  = v); }
    public string Value6 { get => Get("Value6", Settings.Default.Value6, All6);  set => Put("Value6", value, All6,  v => Settings.Default.Value6 = v); }

    public string Name7  { get => Get("Name7",  Settings.Default.Name7,  All7);  set => Put("Name7",  value, All7,  v => Settings.Default.Name7  = v); }
    public string Value7 { get => Get("Value7", Settings.Default.Value7, All7);  set => Put("Value7", value, All7,  v => Settings.Default.Value7 = v); }

    public string Name8  { get => Get("Name8",  Settings.Default.Name8,  All8);  set => Put("Name8",  value, All8,  v => Settings.Default.Name8  = v); }
    public string Value8 { get => Get("Value8", Settings.Default.Value8, All8);  set => Put("Value8", value, All8,  v => Settings.Default.Value8 = v); }

    public string Name9  { get => Get("Name9",  Settings.Default.Name9,  All9);  set => Put("Name9",  value, All9,  v => Settings.Default.Name9  = v); }
    public string Value9 { get => Get("Value9", Settings.Default.Value9, All9);  set => Put("Value9", value, All9,  v => Settings.Default.Value9 = v); }

    public string Name10  { get => Get("Name10",  Settings.Default.Name10,  All10); set => Put("Name10",  value, All10, v => Settings.Default.Name10  = v); }
    public string Value10 { get => Get("Value10", Settings.Default.Value10, All10); set => Put("Value10", value, All10, v => Settings.Default.Value10 = v); }

    // ------------------------------------------------------------------
    // All1..All10 — "apply across all profiles" toggles for the Name/Value
    // pairs above. These ALWAYS round-trip via Settings.Default (the
    // user.config), regardless of the per-profile vs all-profiles choice
    // — the toggle itself is a per-user preference.
    // ------------------------------------------------------------------

    public bool All1  { get => Settings.Default.All1;  set { Settings.Default.All1  = value; SaveAndNotify("All1"); } }
    public bool All2  { get => Settings.Default.All2;  set { Settings.Default.All2  = value; SaveAndNotify("All2"); } }
    public bool All3  { get => Settings.Default.All3;  set { Settings.Default.All3  = value; SaveAndNotify("All3"); } }
    public bool All4  { get => Settings.Default.All4;  set { Settings.Default.All4  = value; SaveAndNotify("All4"); } }
    public bool All5  { get => Settings.Default.All5;  set { Settings.Default.All5  = value; SaveAndNotify("All5"); } }
    public bool All6  { get => Settings.Default.All6;  set { Settings.Default.All6  = value; SaveAndNotify("All6"); } }
    public bool All7  { get => Settings.Default.All7;  set { Settings.Default.All7  = value; SaveAndNotify("All7"); } }
    public bool All8  { get => Settings.Default.All8;  set { Settings.Default.All8  = value; SaveAndNotify("All8"); } }
    public bool All9  { get => Settings.Default.All9;  set { Settings.Default.All9  = value; SaveAndNotify("All9"); } }
    public bool All10 { get => Settings.Default.All10; set { Settings.Default.All10 = value; SaveAndNotify("All10"); } }

    /// <summary>
    /// Free-form notification message displayed at the top of the Options
    /// tab when the active profile changes. Persisted per-profile only —
    /// it deliberately does not have an "All profiles" companion since the
    /// whole point is that it differs between profiles.
    /// </summary>
    public string ProfileSpecificNotificationMessage
    {
        get => PluginSettings.GetValueString("ProfileSpecificNotificationMessage", string.Empty);
        set
        {
            PluginSettings.SetValueString("ProfileSpecificNotificationMessage", value);
            RaisePropertyChanged();
        }
    }

    public event PropertyChangedEventHandler PropertyChanged;

    // ------------------------------------------------------------------
    // Constructor.
    //
    // NINA's plugin host hands us a service for every mediator the plugin
    // could possibly need. Most of these are stashed into static fields
    // for the leaf instructions; a handful are subscribed-to here.
    // ------------------------------------------------------------------

    [ImportingConstructor]
    public WhenPlugin(
        IProfileService profileService,
        IOptionsVM options,
        IImageSaveMediator imageSaveMediator,
        ISwitchMediator switchMediator,
        IWeatherDataMediator weatherDataMediator,
        ICameraMediator cameraMediator,
        IDomeMediator domeMediator,
        IFlatDeviceMediator flatMediator,
        IFilterWheelMediator filterWheelMediator,
        IRotatorMediator rotatorMediator,
        ISafetyMonitorMediator safetyMonitorMediator,
        IFocuserMediator focuserMediator,
        ITelescopeMediator telescopeMediator,
        IImagingMediator imagingMediator,
        ISequenceMediator sequenceMediator,
        IMessageBroker messageBroker,
        IGuiderMediator guiderMediator)
    {
        // Migrate user.config from a previous plugin version on first run.
        if (Settings.Default.UpdateSettings)
        {
            Settings.Default.Upgrade();
            Settings.Default.UpdateSettings = false;
            CoreUtil.SaveSettings(Settings.Default, ".ctor");
        }

        // Per-profile plugin settings live under NINA's profile blob keyed
        // by our plugin GUID; the GUID is exposed by PluginBase.Identifier.
        PluginSettings = new PluginOptionsAccessor(profileService, Guid.Parse(Identifier));
        ProfileService = profileService;

        profileService.ProfileChanged += ProfileService_ProfileChanged;

        // Hook NINA's image pipeline so TakeExposure can capture per-image
        // statistics (LastExposureTime etc.) that expressions can read.
        imagingMediator.ImagePrepared += TakeExposure.ProcessResults;

        SequenceMediator = sequenceMediator;
        FilterWheelMediator = filterWheelMediator;

        // The Symbol class is the global expression-evaluation context;
        // it needs every mediator so it can resolve device variables on
        // demand (e.g. "Camera.CCDTemperature", "Switch.HeatPad").
        Symbol.WhenPluginObject = this;
        Symbol.InitMediators(
            switchMediator, weatherDataMediator, cameraMediator, domeMediator,
            flatMediator, filterWheelMediator, profileService, rotatorMediator,
            safetyMonitorMediator, focuserMediator, telescopeMediator,
            messageBroker, guiderMediator);

        CreateGlobalSetConstants(this);

        // BeforeFinalizeImageSaved fires after the image is on disk but
        // before FITS headers are written; this is the right place for
        // user-defined image patterns derived from arbitrary expressions.
        imageSaveMediator.BeforeFinalizeImageSaved += ImageSaveMediator_BeforeFinalizeImageSaved;

        OpenRoofFilePathDiagCommand = new RelayCommand(OpenRoofFilePathDiag);
    }

    public override Task Teardown()
    {
        ProfileService.ProfileChanged -= ProfileService_ProfileChanged;
        return base.Teardown();
    }

    // ------------------------------------------------------------------
    // Image-save hook: AddImagePattern instructions are scattered through
    // the user's sequence; on every save we evaluate each one and inject
    // the resulting key/value into the FITS header set.
    // ------------------------------------------------------------------

    private Task ImageSaveMediator_BeforeFinalizeImageSaved(object sender, BeforeFinalizeImageSavedEventArgs e)
    {
        foreach (AddImagePattern.ImagePatternExpr imagePattern in AddImagePattern.ImagePatterns)
        {
            ImagePattern pattern = imagePattern.Pattern;
            Expr expr = imagePattern.Expr;

            // Skip orphans — items not currently parented under a sequence
            // container can't be evaluated (no scope for symbol lookup).
            if (expr.SequenceEntity == null || expr.SequenceEntity.Parent == null)
                continue;

            expr.Evaluate();
            string value = expr.Error != null ? "ERROR" : expr.ValueString;

            e.AddImagePattern(new ImagePattern(pattern.Key, pattern.Description, pattern.Category)
            {
                Value = value
            });
        }

        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------
    // Reflection bridge: NINA's ISequenceMediator does not expose its inner
    // ISequenceNavigationVM publicly, but several Powerups instructions
    // need to walk the running tree to find "what's running right now".
    // We grab it once via reflection and cache it.
    // ------------------------------------------------------------------

    /// <summary>
    /// Returns the currently-executing <see cref="ISequenceItem"/>, or
    /// <c>null</c> if the Advanced Sequencer is idle. Implementation walks
    /// private state on <c>SequenceRootContainer</c> via reflection — NINA
    /// has no public surface for this query as of 3.2.0.9001.
    /// </summary>
    public static ISequenceItem GetRunningItem()
    {
        // Lazy-resolve the navigation VM.
        if (sequenceNavigationVM == null)
        {
            FieldInfo field = SequenceMediator.GetType().GetField(
                "sequenceNavigation",
                BindingFlags.Instance | BindingFlags.NonPublic);

            if (field != null)
            {
                sequenceNavigationVM = (ISequenceNavigationVM)field.GetValue(SequenceMediator);
                s2vm = sequenceNavigationVM.Sequence2VM;
            }
        }
        else if (s2vm == null)
        {
            s2vm = sequenceNavigationVM.Sequence2VM;
        }

        try
        {
            if (!SequenceMediator.IsAdvancedSequenceRunning())
                return null;

            ISequenceRootContainer mainContainer = s2vm.Sequencer.MainContainer;

            // SequenceRootContainer.runningItems is a private List<ISequenceItem>;
            // the head of the list is the currently-running leaf instruction.
            FieldInfo field2 = typeof(SequenceRootContainer).GetField(
                "runningItems",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (field2 == null) return null;

            try
            {
                var list = (System.Collections.Generic.List<ISequenceItem>)field2.GetValue(mainContainer);
                if (list.Count > 0) return list[0];
            }
            catch (Exception)
            {
                Logger.Error("Can't get running items!");
            }
        }
        catch (Exception ex)
        {
            Logger.Warning("Can't get running items: " + ex.Message);
        }

        return null;
    }

    // ------------------------------------------------------------------
    // Profile/lat-lon helpers — convenience read-throughs to
    // ProfileService that don't require callers to navigate
    // .ActiveProfile.AstrometrySettings themselves.
    // ------------------------------------------------------------------

    private void ProfileService_ProfileChanged(object sender, EventArgs e)
    {
        Globals.Items.Clear();
        CreateGlobalSetConstants(this);
        RaisePropertyChanged(nameof(ProfileSpecificNotificationMessage));
    }

    public static double GetLatitude()  => ProfileService.ActiveProfile.AstrometrySettings.Latitude;
    public static double GetLongitude() => ProfileService.ActiveProfile.AstrometrySettings.Longitude;

    // ------------------------------------------------------------------
    // Roof-status file picker. The roof-status file is a plain text file
    // whose contents are compared against RoofOpenString to decide if the
    // observatory is open; a SafeTrigger reads it on a watchdog timer.
    // ------------------------------------------------------------------

    private void OpenRoofFilePathDiag(object obj)
    {
        OpenFileDialog dlg = GetFilteredFileDialog(string.Empty, string.Empty, "Text File (*.txt)|*.txt");
        if (dlg.ShowDialog() == true)
            RoofStatus = dlg.FileName;
    }

    public static OpenFileDialog GetFilteredFileDialog(string path, string filename, string filter)
    {
        var dlg = new OpenFileDialog();
        if (File.Exists(path))
            dlg.InitialDirectory = Path.GetDirectoryName(path);
        dlg.FileName = filename;
        dlg.Filter = filter;
        return dlg;
    }

    // ------------------------------------------------------------------
    // CreateGlobalSetConstants — re-seeds the Globals container with one
    // SetConstant child per Name<i>/Value<i>/All<i> triple. Called from
    // ctor and again whenever the active profile changes (per-profile
    // values move with it).
    // ------------------------------------------------------------------

    private void CreateGlobalSetConstants(WhenPlugin plugin)
    {
        Globals.Name = "Global Constants";

        // Touch Settings.Default so its lazy-load happens before we read
        // the per-slot values (otherwise the first iteration could see
        // null where defaults should be).
        _ = Settings.Default;

        AddGlobal(Name1,  Value1,  All1,  "Name1",  "Value1",  "All1");
        AddGlobal(Name2,  Value2,  All2,  "Name2",  "Value2",  "All2");
        AddGlobal(Name3,  Value3,  All3,  "Name3",  "Value3",  "All3");
        AddGlobal(Name4,  Value4,  All4,  "Name4",  "Value4",  "All4");
        AddGlobal(Name5,  Value5,  All5,  "Name5",  "Value5",  "All5");
        AddGlobal(Name6,  Value6,  All6,  "Name6",  "Value6",  "All6");
        AddGlobal(Name7,  Value7,  All7,  "Name7",  "Value7",  "All7");
        AddGlobal(Name8,  Value8,  All8,  "Name8",  "Value8",  "All8");
        AddGlobal(Name9,  Value9,  All9,  "Name9",  "Value9",  "All9");
        AddGlobal(Name10, Value10, All10, "Name10", "Value10", "All10");

        foreach (ISequenceItem item in Globals.Items)
        {
            ((NINA.Sequencer.DragDrop.IDroppable)item).AttachNewParent(Globals);
            item.Icon = ConstantsIcon;
            item.Name = "Global Constant";
        }

        Globals.Validate();
        RaisePropertyChanged(nameof(Globals));
    }

    /// <summary>Adds one global SetConstant row to <see cref="Globals"/>.</summary>
    private void AddGlobal(string constant, string valueExpr, bool allProfiles,
                            string nameKey, string valueKey, string allKey)
    {
        Globals.Items.Add(new SetConstant
        {
            Constant    = constant,
            CValueExpr  = valueExpr,
            AllProfiles = allProfiles,
            GlobalName  = nameKey,
            GlobalValue = valueKey,
            GlobalAll   = allKey
        });
    }

    // ------------------------------------------------------------------
    // Settings plumbing.
    //
    // Get/Put are the per-slot read/write helpers used by Name/Value
    // properties above; they pick the per-profile or all-profiles store
    // depending on the matching All<i> toggle.
    // ------------------------------------------------------------------

    private static string Get(string key, string fallback, bool allProfiles) =>
        allProfiles ? fallback : PluginSettings.GetValueString(key, fallback);

    private void Put(string key, string value, bool allProfiles, Action<string> setShared)
    {
        if (allProfiles) setShared(value);
        else             PluginSettings.SetValueString(key, value);
        CoreUtil.SaveSettings(Settings.Default, key);
        RaisePropertyChanged(key);
    }

    private void SaveAndNotify([CallerMemberName] string propertyName = null)
    {
        CoreUtil.SaveSettings(Settings.Default, propertyName);
        RaisePropertyChanged(propertyName);
    }

    private string GetValue(string name) => PluginSettings.GetValueString(name, string.Empty);

    private void SetValue(string name, string value)
    {
        PluginSettings.SetValueString(name, value);
        CoreUtil.SaveSettings(Settings.Default, "SetValue");
    }

    protected void RaisePropertyChanged([CallerMemberName] string propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
