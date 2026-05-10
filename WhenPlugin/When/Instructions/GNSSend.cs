using System;
using System.ComponentModel.Composition;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Sends a Ground Network Service notification (custom message via NINA's notification bus).</summary>
[ExportMetadata("Name", "Send via GNS")]
[ExportMetadata("Description", "Send a message via GNS, including Powerups Expressions.")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class GNSSend : IfCommand
{
	public ICommand DropIntoIfCommand { get; set; }

	[ImportingConstructor]
	public GNSSend()
	{
		base.Condition = new IfContainer();
		base.Instructions = new IfContainer();
		DropIntoIfCommand = new RelayCommand<DropIntoParameters>(DropIntoCondition, false);
	}

	public GNSSend(GNSSend copyMe)
		: this()
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			base.Condition = copyMe.Condition.Clone();
			base.Instructions = copyMe.Instructions.Clone();
		}
	}

	public override object Clone()
	{
		return new GNSSend(this);
	}

	public string ProcessedScript(string message)
	{
		string text = message;
		if (text != null)
		{
			while (true)
			{
				string value = Regex.Match(text, "\\{([^\\}]+)\\}").Groups[1].Value;
				if (value == null)
				{
					Logger.Error("toReplace is null?");
					break;
				}
				if (value.Length == 0)
				{
					break;
				}
				Expr expr = new Expr((ISequenceEntity)this, value, "Any");
				if (expr.Error != null)
				{
					Logger.Warning("Send via GNS, error processing script, " + expr.Error);
					text = text.Replace("{" + value + "}", expr.Error);
				}
				else
				{
					text = ((expr.StringValue == null) ? text.Replace("{" + value + "}", expr.ValueString) : text.Replace("{" + value + "}", expr.StringValue));
				}
				Logger.Info("Replacing " + value + " with " + expr.ValueString);
			}
		}
		return text;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		ISequenceItem condition = ((SequenceContainer)base.Condition).Items[0];
		if (condition == null)
		{
			this.Status = SequenceEntityStatus.FAILED;
			return;
		}
		((ISequenceEntity)condition).Status = SequenceEntityStatus.CREATED;
		PropertyInfo messageProperty = ((object)condition).GetType().GetProperty("Text");
		if (messageProperty == null)
		{
			throw new SequenceEntityFailedException("Not a GNS instruction?");
		}
		string message = (string)messageProperty.GetValue(condition);
		if (message == null)
		{
			throw new SequenceEntityFailedException("Message is null?");
		}
		message = message.Replace('\t', ' ');
		string text = ProcessedScript(message);
		Logger.Info("Sending to GNS: " + text);
		if (text == null)
		{
			throw new SequenceEntityFailedException("Processed message is null?");
		}
		messageProperty.SetValue(condition, text, null);
		((IDroppable)condition).AttachNewParent(this.Parent);
		await condition.Run(progress, token);
		messageProperty.SetValue(condition, message, null);
	}

	public void DropIntoCondition(DropIntoParameters parameters)
	{
		lock (IfCommand.lockObj)
		{
			IDroppable source = parameters.Source;
			ISequenceItem val = (source as ISequenceItem);
			ISequenceItem val2 = (ISequenceItem)((((IDroppable)val).Parent == null || parameters.Duplicate) ? ((object)(ISequenceItem)((ICloneable)val).Clone()) : ((object)val));
			if ((object)((IDroppable)val2).Parent != base.Condition)
			{
				ISequenceContainer parent = ((IDroppable)val2).Parent;
				if (parent != null)
				{
					parent.Remove(val2);
				}
				((IDroppable)val2).AttachNewParent((ISequenceContainer)base.Condition);
			}
			((SequenceContainer)base.Condition).Items.Clear();
			((SequenceContainer)base.Condition).Items.Add(val2);
		}
	}

	public override bool Validate()
	{
		base.Issues.Clear();
		if (base.Condition == null || ((SequenceContainer)base.Condition).Items.Count == 0)
		{
			issues.Add("There must be a GNS instruction included in this instruction");
		}
		else if (((object)((SequenceContainer)base.Condition).Items[0]).GetType().GetProperty("Text") == null)
		{
			issues.Add("This instruction cannot be used with Send via GNS");
		}
		this.RaisePropertyChanged("Issues");
		return issues.Count == 0;
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: GNSSend";
	}
}
