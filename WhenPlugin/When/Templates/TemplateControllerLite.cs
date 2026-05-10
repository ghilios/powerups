using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using NINA.Core.Locale;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Serialization;

namespace WhenPlugin.When;

/// <summary>Lite re-implementation of NINA's TemplateController — watches the user templates folder for changes.</summary>
public class TemplateControllerLite
{
	private readonly SequenceJsonConverter sequenceJsonConverter;

	private readonly IProfileService profileService;

	private readonly string defaultTemplatePath;

	private FileSystemWatcher sequenceTemplateFolderWatcher;

	private string userTemplatePath;

	public const string DefaultTemplatesGroup = "LblTemplate_DefaultTemplates";

	private const string UserTemplatesGroup = "LblTemplate_UserTemplates";

	public const string TemplateFileExtension = ".template.json";

	private ISequenceSettings activeSequenceSettings;

	public static object TemplateLock = new object();

	private bool updated;

	public IList<TemplatedSequenceContainer> UserTemplates => Templates.Where((TemplatedSequenceContainer t) => t.Group == "LblTemplate_UserTemplates").ToList();

	public IList<TemplatedSequenceContainer> Templates { get; }

	public IList<TemplatedSequenceContainer> TBRTemplates { get; set; }

	public string UpdatedFile { get; set; }

	public bool Updated
	{
		get
		{
			if (updated)
			{
				updated = false;
				return true;
			}
			return updated;
		}
		set
		{
			updated = value;
		}
	}

	public TemplateControllerLite(SequenceJsonConverter sequenceJsonConverter, IProfileService profileService)
	{
		TemplateControllerLite templateControllerLite = this;
		lock (TemplateLock)
		{
			this.sequenceJsonConverter = sequenceJsonConverter;
			this.profileService = profileService;
			defaultTemplatePath = Path.Combine(CoreUtil.APPLICATIONDIRECTORY, "Sequencer", "Examples");
			Templates = new List<TemplatedSequenceContainer>();
			try
			{
				if (!Directory.Exists(defaultTemplatePath))
				{
					Directory.CreateDirectory(defaultTemplatePath);
				}
				string[] files = Directory.GetFiles(defaultTemplatePath, "*.template.json");
				foreach (string path in files)
				{
					try
					{
						ISequenceContainer val = sequenceJsonConverter.Deserialize(File.ReadAllText(path));
						if (!(val is ISequenceRootContainer))
						{
							Templates.Add(new TemplatedSequenceContainer(profileService, "LblTemplate_DefaultTemplates", val));
						}
					}
					catch (Exception ex)
					{
						Logger.Error("Invalid template JSON", ex);
					}
				}
				TBRTemplates = new List<TemplatedSequenceContainer>();
				foreach (TemplatedSequenceContainer template in Templates)
				{
					TBRTemplates.Add(template);
				}
			}
			catch (Exception ex2)
			{
				Logger.Error("Error occurred while loading default templates", ex2);
			}
			LoadUserTemplates().ContinueWith(delegate
			{
				templateControllerLite.sequenceTemplateFolderWatcher = new FileSystemWatcher(profileService.ActiveProfile.SequenceSettings.SequencerTemplatesFolder, "*.template.json");
				templateControllerLite.sequenceTemplateFolderWatcher.Changed += templateControllerLite.SequenceTemplateFolderWatcher_Changed;
				templateControllerLite.sequenceTemplateFolderWatcher.Deleted += templateControllerLite.SequenceTemplateFolderWatcher_Changed;
				templateControllerLite.sequenceTemplateFolderWatcher.IncludeSubdirectories = true;
				templateControllerLite.sequenceTemplateFolderWatcher.EnableRaisingEvents = true;
				profileService.ProfileChanged += templateControllerLite.ProfileService_ProfileChanged;
				templateControllerLite.activeSequenceSettings = profileService.ActiveProfile.SequenceSettings;
				((INotifyPropertyChanged)templateControllerLite.activeSequenceSettings).PropertyChanged += templateControllerLite.SequenceSettings_SequencerTemplatesFolderChanged;
			});
		}
	}

	private async void SequenceTemplateFolderWatcher_Changed(object sender, FileSystemEventArgs e)
	{
		try
		{
			sequenceTemplateFolderWatcher.EnableRaisingEvents = false;
			await LoadUserTemplates();
			Updated = true;
			UpdatedFile = e.Name;
		}
		finally
		{
			sequenceTemplateFolderWatcher.EnableRaisingEvents = true;
		}
	}

	private async void SequenceSettings_SequencerTemplatesFolderChanged(object sender, EventArgs e)
	{
		if ((e as PropertyChangedEventArgs)?.PropertyName == "SequencerTemplatesFolder")
		{
			sequenceTemplateFolderWatcher.Path = profileService.ActiveProfile.SequenceSettings.SequencerTemplatesFolder;
			try
			{
				sequenceTemplateFolderWatcher.EnableRaisingEvents = false;
				await LoadUserTemplates();
			}
			finally
			{
				sequenceTemplateFolderWatcher.EnableRaisingEvents = true;
			}
		}
	}

	private async void ProfileService_ProfileChanged(object sender, EventArgs e)
	{
		((INotifyPropertyChanged)activeSequenceSettings).PropertyChanged -= SequenceSettings_SequencerTemplatesFolderChanged;
		activeSequenceSettings = profileService.ActiveProfile.SequenceSettings;
		((INotifyPropertyChanged)activeSequenceSettings).PropertyChanged += SequenceSettings_SequencerTemplatesFolderChanged;
		try
		{
			sequenceTemplateFolderWatcher.EnableRaisingEvents = false;
			await LoadUserTemplates();
		}
		finally
		{
			sequenceTemplateFolderWatcher.EnableRaisingEvents = true;
		}
	}

	private Task LoadUserTemplates()
	{
		return Task.Run(async delegate
		{
			try
			{
				userTemplatePath = profileService.ActiveProfile.SequenceSettings.SequencerTemplatesFolder;
				string[] rootParts = userTemplatePath.Split(new char[1] { Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
				if (!Directory.Exists(userTemplatePath))
				{
					Directory.CreateDirectory(userTemplatePath);
				}
				foreach (TemplatedSequenceContainer template in Templates.Where((TemplatedSequenceContainer t) => t.Group != "LblTemplate_DefaultTemplates").ToList())
				{
					await ((DispatcherObject)Application.Current).Dispatcher.BeginInvoke((DispatcherPriority)9, (Delegate)(Action)delegate
					{
						Templates.Remove(template);
					});
				}
				string[] files = Directory.GetFiles(userTemplatePath, "*.template.json", SearchOption.AllDirectories);
				foreach (string text in files)
				{
					try
					{
						ISequenceContainer val = sequenceJsonConverter.Deserialize(File.ReadAllText(text));
						if (!(val is ISequenceRootContainer))
						{
							TemplatedSequenceContainer val2 = new TemplatedSequenceContainer(profileService, "LblTemplate_UserTemplates", val);
							FileInfo fileInfo = new FileInfo(text);
							((ISequenceEntity)val).Name = fileInfo.Name.Replace(".template.json", "");
							string[] first = fileInfo.Directory.FullName.Split(new char[1] { Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
							val2.SubGroups = first.Except(rootParts).ToArray();
							Templates.Add(val2);
						}
					}
					catch (Exception ex)
					{
						Logger.Error("Invalid template JSON", ex);
					}
				}
				Updated = true;
				lock (TemplateLock)
				{
					TBRTemplates = new List<TemplatedSequenceContainer>();
					foreach (TemplatedSequenceContainer template2 in Templates)
					{
						TBRTemplates.Add(template2);
					}
				}
			}
			catch (Exception ex2)
			{
				Logger.Error(ex2);
				Notification.ShowError(Loc.Instance["Lbl_SequenceTemplateController_LoadUserTemplatesFailed"]);
			}
		});
	}
}
