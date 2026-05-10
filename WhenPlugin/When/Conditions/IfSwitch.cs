using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Validations;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Container whose instructions run when a switch device matches a specific predicate.</summary>
[ExportMetadata("Name", "If Switch/Weather (Deprecated; use If)")]
[ExportMetadata("Description", "Executes an instruction set if the expression, based on current switch and/or weather values, is true")]
[ExportMetadata("Icon", "SwitchesSVG")]
[ExportMetadata("Category", "Switch")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class IfSwitch : IfCommand, IValidatable
{
	private ISwitchMediator switchMediator;

	private IWeatherDataMediator weatherMediator;

	[JsonProperty]
	public string Predicate { get; set; }

	[ImportingConstructor]
	public IfSwitch(ISwitchMediator switchMediator, IWeatherDataMediator weatherMediator)
	{
		Predicate = "";
		base.Instructions = new IfContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		this.switchMediator = switchMediator;
		this.weatherMediator = weatherMediator;
	}

	public IfSwitch(IfSwitch copyMe)
		: this(copyMe.switchMediator, copyMe.weatherMediator)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			Predicate = copyMe.Predicate;
			base.Instructions = copyMe.Instructions.Clone();
			((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
			base.Instructions.PseudoParent = (ISequenceEntity)this;
		}
	}

	public override object Clone()
	{
		return new IfSwitch(this);
	}

	public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		throw new SequenceEntityFailedException("IfSwitch has been replaced by If");
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: IfSwitch";
	}

	public new bool Validate()
	{
		List<string> list = new List<string>();
		list.Add("This instruction is obsolete; please use the If instruction instead");
		base.Issues = list;
		return false;
	}

	public bool Check()
	{
		return false;
	}
}
