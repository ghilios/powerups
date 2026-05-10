using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Switches the filter wheel to a filter selected by an expression (filter name or index).</summary>
[ExportMetadata("Name", "Switch Filter +")]
[ExportMetadata("Description", "Lbl_SequenceItem_FilterWheel_SwitchFilter_Description")]
[ExportMetadata("Icon", "FW_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Enhanced Instructions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SwitchFilter : SequenceItem, IValidatable
{
	public static IProfileService ProfileService;

	public static IFilterWheelMediator FilterWheelMediator;

	private IList<string> issues = new List<string>();

	private List<string> iFilterNames = new List<string>();

	private string iFilterExpr;

	private int iFilter = -1;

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

	public Expr FExpr { get; set; }

	public FilterInfo FInfo { get; set; } = new FilterInfo();

	public bool CVFilter { get; set; }

	public string SelectedFilter { get; set; }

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
			if (filterWheelFilters != null)
			{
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
			}
			else
			{
				Logger.Warning("FilterExpr, fwi is null!");
			}
			if (Filter == -1 && !value.Equals("(Current)"))
			{
				CVFilter = true;
				if (FExpr.Value == double.NegativeInfinity && FExpr.Error == "Syntax error" && FExpr.StringValue.StartsWith("Filter_"))
				{
					FilterExpr = FExpr.StringValue.Substring(7);
					return;
				}
				if (FExpr.Error == null && FExpr.Value < (double)(((Collection<FilterInfo>)filterWheelFilters)?.Count ?? 10000))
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

	[OnDeserialized]
	public void OnDeserialized(StreamingContext context)
	{
		MatchFilter();
	}

	[ImportingConstructor]
	public SwitchFilter(IProfileService profileservice, IFilterWheelMediator filterWheelMediator)
	{
		ProfileService = profileservice;
		FilterWheelMediator = filterWheelMediator;
		WeakEventManager<IProfileService, EventArgs>.AddHandler(ProfileService, "ProfileChanged", (EventHandler<EventArgs>)ProfileService_ProfileChanged);
		FExpr = new Expr((ISequenceEntity)this);
	}

	private void MatchFilter()
	{
		try
		{
			FilterInfo fInfo = FInfo;
			short idx = (short)((fInfo != null) ? fInfo.Position : (-1));
			FInfo = ((IEnumerable<FilterInfo>)ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters)?.FirstOrDefault(delegate(FilterInfo x)
			{
				string name = x.Name;
				FilterInfo fInfo2 = FInfo;
				return name == ((fInfo2 != null) ? fInfo2.Name : null);
			});
			if (FInfo == null && idx >= 0)
			{
				FInfo = ((IEnumerable<FilterInfo>)ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters)?.FirstOrDefault((FilterInfo x) => x.Position == idx);
			}
		}
		catch (Exception ex)
		{
			Logger.Error(ex);
		}
	}

	private void ProfileService_ProfileChanged(object sender, EventArgs e)
	{
		MatchFilter();
	}

	private SwitchFilter(SwitchFilter cloneMe)
		: this(ProfileService, FilterWheelMediator)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
		Filter = cloneMe.Filter;
		FilterExpr = cloneMe.FilterExpr;
		FExpr = new Expr((ISequenceEntity)this, cloneMe.FExpr.Expression, "Integer");
	}

	public override object Clone()
	{
		return new SwitchFilter(this);
	}

	private void SetFInfo()
	{
		FilterWheelInfo info = ((IDeviceMediator<IFilterWheelVM, IFilterWheelConsumer, FilterWheelInfo>)(object)FilterWheelMediator).GetInfo();
		ObserveAllCollection<FilterInfo> filterWheelFilters = ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters;
		if (Filter == -1)
		{
			if (((DeviceInfo)info).Connected && info.SelectedFilter != null)
			{
				Filter = info.SelectedFilter.Position;
			}
			FInfo = info.SelectedFilter;
		}
		else if (Filter < ((Collection<FilterInfo>)filterWheelFilters).Count)
		{
			FInfo = ((Collection<FilterInfo>)filterWheelFilters)[Filter];
		}
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (this.Parent is SmartExposure smartExposure)
		{
			FExpr = smartExposure.FExpr;
			if (FExpr.Value == double.NegativeInfinity)
			{
				FilterExpr = FExpr.StringValue;
			}
		}
		if (FInfo != null)
		{
			return FilterWheelMediator.ChangeFilter(FInfo, token, progress);
		}
		throw new SequenceItemSkippedException("Skipping SwitchFilter - No Filter was selected");
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		if (FInfo != null && !((DeviceInfo)((IDeviceMediator<IFilterWheelVM, IFilterWheelConsumer, FilterWheelInfo>)(object)FilterWheelMediator).GetInfo()).Connected)
		{
			list.Add(Loc.Instance["LblFilterWheelNotConnected"]);
		}
		if (FilterNames.Count == 0)
		{
			foreach (FilterInfo item in (Collection<FilterInfo>)ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters)
			{
				FilterNames.Add(item.Name);
			}
			this.RaisePropertyChanged("FilterNames");
		}
		if (CVFilter)
		{
			if (FExpr.Expression.Length == 0)
			{
				FExpr.Expression = "(Current)";
			}
			FExpr.Validate();
			if (FExpr.Error == null)
			{
				Filter = (int)FExpr.Value;
			}
			SetFInfo();
			Expr.AddExprIssues(list, FExpr);
		}
		Issues = list;
		return list.Count == 0;
	}

	public override void AfterParentChanged()
	{
		Validate();
	}

	public override string ToString()
	{
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(28, 3);
		defaultInterpolatedStringHandler.AppendLiteral("Category: ");
		defaultInterpolatedStringHandler.AppendFormatted(this.Category);
		defaultInterpolatedStringHandler.AppendLiteral(", Item: ");
		defaultInterpolatedStringHandler.AppendFormatted("SwitchFilter");
		defaultInterpolatedStringHandler.AppendLiteral(", Filter: ");
		FilterInfo fInfo = FInfo;
		defaultInterpolatedStringHandler.AppendFormatted((fInfo != null) ? fInfo.Name : null);
		return defaultInterpolatedStringHandler.ToStringAndClear();
	}
}
