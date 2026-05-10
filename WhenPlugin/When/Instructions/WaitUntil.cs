using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Waits until a wall-clock time computed by an expression.</summary>
[ExportMetadata("Name", "Wait Until")]
[ExportMetadata("Description", "Waits until the expression is true.")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
public class WaitUntil : SequenceItem, IValidatable, ITrueFalse
{
	private ISafetyMonitorMediator safetyMonitorMediator;

	protected ISequenceMediator sequenceMediator;

	private IProfileService profileService;

	private Expr _PredicateExpr;

	private IList<string> issues = new List<string>();

	[JsonProperty]
	public string Predicate
	{
		get
		{
			return null;
		}
		set
		{
			PredicateExpr.Expression = value;
			this.RaisePropertyChanged("PredicateExpr");
		}
	}

	[JsonProperty]
	public Expr PredicateExpr
	{
		get
		{
			return _PredicateExpr;
		}
		set
		{
			_PredicateExpr = value;
			this.RaisePropertyChanged("PredicateExpr");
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
			issues = value;
			this.RaisePropertyChanged("Issues");
		}
	}

	public TimeSpan WaitInterval { get; set; } = TimeSpan.FromSeconds(5.0);

	[ImportingConstructor]
	public WaitUntil(ISafetyMonitorMediator safetyMonitorMediator, ISequenceMediator seqMediator, IProfileService pService)
	{
		this.safetyMonitorMediator = safetyMonitorMediator;
		sequenceMediator = seqMediator;
		profileService = pService;
		PredicateExpr = new Expr((ISequenceEntity)this);
	}

	private WaitUntil(WaitUntil cloneMe)
		: this(cloneMe.safetyMonitorMediator, cloneMe.sequenceMediator, cloneMe.profileService)
	{
		this.CopyMetaData((SequenceItem)cloneMe);
	}

	public override object Clone()
	{
		WaitUntil waitUntil = new WaitUntil(this);
		waitUntil.PredicateExpr = new Expr((ISequenceEntity)waitUntil, PredicateExpr.Expression);
		return waitUntil;
	}

	public bool Validate()
	{
		List<string> list = new List<string>();
		Expr.AddExprIssues(list, PredicateExpr);
		Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: WaitUntil";
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		while (this.Parent != null)
		{
			PredicateExpr.Evaluate();
			if (string.Equals(PredicateExpr.ValueString, "0", StringComparison.OrdinalIgnoreCase) || PredicateExpr.Error != null)
			{
				progress?.Report(new ApplicationStatus
				{
					Status = "Waiting..."
				});
				await CoreUtil.Wait(WaitInterval, token, (IProgress<ApplicationStatus>)null, "");
				continue;
			}
			break;
		}
	}
}
