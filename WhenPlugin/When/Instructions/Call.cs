using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Accord.Math;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Validations;
using NINA.ViewModel.Sequencer;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Inserts (calls) a previously-defined template by reference, executing its instructions in-place.</summary>
[ExportMetadata("Name", "Call")]
[ExportMetadata("Description", "Call a Function (Template).")]
[ExportMetadata("Icon", "BoxClosedSVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class Call : IfCommand, IValidatable
{
	protected static ISequenceMediator sequenceMediator;

	protected static ISequenceNavigationVM sequenceNavigationVM;

	protected static TemplateController ninaTemplateController;

	protected static TemplateControllerLite templateController;

	private static SequenceJsonConverter sequenceJsonConverter;

	private static IProfileService profileService;

	private static ISequencerFactory sequencerFactory;

	private static object TemplateLock = new object();

	public static int instanceNumber = 0;

	private IfContainer iInstructions;

	private Expr _Arg1Expr;

	private Expr _Arg2Expr;

	private Expr _Arg3Expr;

	private Expr _Arg4Expr;

	private Expr _Arg5Expr;

	private Expr _Arg6Expr;

	private Expr _ResultExpr;

	private string iTemplateName;

	private TemplatedSequenceContainer selectedTemplate;

	private Stack<string> cycleStack = new Stack<string>();

	private static int CallID = 0;

	[JsonProperty]
	public Expr Arg1Expr
	{
		get
		{
			return _Arg1Expr;
		}
		set
		{
			_Arg1Expr = value;
			this.RaisePropertyChanged("Arg1Expr");
		}
	}

	[JsonProperty]
	public Expr Arg2Expr
	{
		get
		{
			return _Arg2Expr;
		}
		set
		{
			_Arg2Expr = value;
			this.RaisePropertyChanged("Arg2Expr");
		}
	}

	[JsonProperty]
	public Expr Arg3Expr
	{
		get
		{
			return _Arg3Expr;
		}
		set
		{
			_Arg3Expr = value;
			this.RaisePropertyChanged("Arg3Expr");
		}
	}

	[JsonProperty]
	public Expr Arg4Expr
	{
		get
		{
			return _Arg4Expr;
		}
		set
		{
			_Arg4Expr = value;
			this.RaisePropertyChanged("Arg4Expr");
		}
	}

	[JsonProperty]
	public Expr Arg5Expr
	{
		get
		{
			return _Arg5Expr;
		}
		set
		{
			_Arg5Expr = value;
			this.RaisePropertyChanged("Arg5Expr");
		}
	}

	[JsonProperty]
	public Expr Arg6Expr
	{
		get
		{
			return _Arg6Expr;
		}
		set
		{
			_Arg6Expr = value;
			this.RaisePropertyChanged("Arg6Expr");
		}
	}

	[JsonProperty]
	public Expr ResultExpr
	{
		get
		{
			return _ResultExpr;
		}
		set
		{
			_ResultExpr = value;
			this.RaisePropertyChanged("ResultExpr");
		}
	}

	public int Id { get; set; }

	[JsonProperty]
	public string TemplateName
	{
		get
		{
			return iTemplateName;
		}
		set
		{
			iTemplateName = value;
			this.RaisePropertyChanged("TemplateName");
		}
	}

	public bool TemplateNameIsTrue => TemplateName == null;

	public IList<TemplatedSequenceContainer> Templates
	{
		get
		{
			lock (TemplateLock)
			{
				return templateController.TBRTemplates;
			}
		}
	}

	public TemplatedSequenceContainer[] SortedTemplates
	{
		get
		{
			lock (TemplateLock)
			{
				_ = Templates;
				TemplatedSequenceContainer[] array = Templates.ToArray();
				Accord.Math.Vector.Sort<TemplatedSequenceContainer>(array, (Comparison<TemplatedSequenceContainer>)TemplateCompare, false, true);
				return array;
			}
		}
	}

	public TemplatedSequenceContainer SelectedTemplate
	{
		get
		{
			return selectedTemplate;
		}
		set
		{
			if (value == null)
			{
				value = FindTemplate(TemplateName);
				if (value == null)
				{
					return;
				}
			}
			selectedTemplate = value;
			if (((SequenceContainer)base.Instructions).Items.Count > 0)
			{
				((SequenceContainer)base.Instructions).Items.Clear();
			}
			TemplateName = ((ISequenceEntity)selectedTemplate.Container).Name;
			this.RaisePropertyChanged("SelectedTemplate");
			this.RaisePropertyChanged("TemplateNameIsTrue");
			Validate();
		}
	}

	[ImportingConstructor]
	public Call(ISequenceMediator seqMediator, IProfileService pService)
	{
		sequenceMediator = seqMediator;
		profileService = pService;
		base.Instructions = new TemplateContainer();
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
		((SequenceContainer)base.Instructions).Name = this.Name;
		((SequenceItem)base.Instructions).Icon = this.Icon;
		this.Name = this.Name;
		Id = ++instanceNumber;
		base.Condition = new IfContainer();
		if (sequenceNavigationVM == null || templateController == null)
		{
			FieldInfo field = ((object)sequenceMediator).GetType().GetField("sequenceNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field != null)
			{
				sequenceNavigationVM = (ISequenceNavigationVM)field.GetValue(sequenceMediator);
				ISequence2VM sequence2VM = sequenceNavigationVM.Sequence2VM;
				if (sequence2VM != null)
				{
					sequencerFactory = sequence2VM.SequencerFactory;
					ninaTemplateController = (TemplateController)((object)sequence2VM).GetType().GetRuntimeProperty("TemplateController").GetValue(sequence2VM);
					field = ((object)ninaTemplateController).GetType().GetField("sequenceJsonConverter", BindingFlags.Instance | BindingFlags.NonPublic);
					sequenceJsonConverter = (SequenceJsonConverter)field.GetValue(ninaTemplateController);
					templateController = new TemplateControllerLite(sequenceJsonConverter, profileService);
				}
			}
		}
		Arg1Expr = new Expr((ISequenceEntity)this);
		Arg2Expr = new Expr((ISequenceEntity)this);
		Arg3Expr = new Expr((ISequenceEntity)this);
		Arg4Expr = new Expr((ISequenceEntity)this);
		Arg5Expr = new Expr((ISequenceEntity)this);
		Arg6Expr = new Expr((ISequenceEntity)this);
		ResultExpr = new Expr((ISequenceEntity)this);
	}

	[OnSerializing]
	public void OnSerializingMethod(StreamingContext context)
	{
		iInstructions = base.Instructions;
		base.Instructions = new TemplateContainer();
	}

	[OnSerialized]
	public void OnSerializedMethod(StreamingContext context)
	{
		base.Instructions = iInstructions;
	}

	public Call(Call copyMe)
		: this(sequenceMediator, profileService)
	{
		if (copyMe != null)
		{
			this.CopyMetaData((SequenceItem)copyMe);
			try
			{
				base.Instructions = (TemplateContainer)copyMe.Instructions.Clone();
			}
			catch (Exception)
			{
				base.Instructions = copyMe.Instructions.Clone();
			}
			base.Instructions.PseudoParent = (ISequenceEntity)this;
			((SequenceContainer)base.Instructions).Name = this.Name;
			((SequenceItem)base.Instructions).Icon = this.Icon;
			if (copyMe.Condition == null)
			{
				base.Condition = new IfContainer();
			}
			else
			{
				base.Condition = copyMe.Condition.Clone();
			}
		}
	}

	private int TemplateCompare(TemplatedSequenceContainer a, TemplatedSequenceContainer b)
	{
		return string.Compare(((ISequenceEntity)a.Container).Name, ((ISequenceEntity)b.Container).Name);
	}

	public override object Clone()
	{
		Call obj = new Call(this)
		{
			TemplateName = TemplateName
		};
		if (TemplateName != null && templateController != null)
		{
			TemplatedSequenceContainer val = FindTemplate(TemplateName);
			if (val != null)
			{
				SelectedTemplate = val;
				TemplateName = ((ISequenceEntity)val.Container).Name;
				this.RaisePropertyChanged("TemplateNameIsTrue");
			}
		}
		obj.Arg1Expr = new Expr((ISequenceEntity)obj, Arg1Expr.Expression, "Any");
		obj.Arg2Expr = new Expr((ISequenceEntity)obj, Arg2Expr.Expression, "Any");
		obj.Arg3Expr = new Expr((ISequenceEntity)obj, Arg3Expr.Expression, "Any");
		obj.Arg4Expr = new Expr((ISequenceEntity)obj, Arg4Expr.Expression, "Any");
		obj.Arg5Expr = new Expr((ISequenceEntity)obj, Arg5Expr.Expression, "Any");
		obj.Arg6Expr = new Expr((ISequenceEntity)obj, Arg6Expr.Expression, "Any");
		obj.ResultExpr = new Expr((ISequenceEntity)obj, ResultExpr.Expression);
		return obj;
	}

	private TemplatedSequenceContainer FindTemplate(string name)
	{
		lock (TemplateLock)
		{
			for (int i = 0; i < 4; i++)
			{
				try
				{
					foreach (TemplatedSequenceContainer template in Templates)
					{
						if (((ISequenceEntity)template.Container).Name.Equals(name))
						{
							return template;
						}
					}
				}
				catch (Exception)
				{
					Thread.Sleep(100);
				}
			}
			return null;
		}
	}

	public override void ResetProgress()
	{
		base.ResetProgress();
		((SequenceContainer)base.Instructions).IsExpanded = false;
		if (Symbol.SymbolCache.TryGetValue(this.Parent, out var value))
		{
			Symbol value2;
			if (Arg1Expr.Expression.Length > 0)
			{
				value.TryRemove("Arg1", out value2);
			}
			if (Arg2Expr.Expression.Length > 0)
			{
				value.TryRemove("Arg2", out value2);
			}
			if (Arg3Expr.Expression.Length > 0)
			{
				value.TryRemove("Arg3", out value2);
			}
			if (Arg4Expr.Expression.Length > 0)
			{
				value.TryRemove("Arg4", out value2);
			}
			if (Arg5Expr.Expression.Length > 0)
			{
				value.TryRemove("Arg5", out value2);
			}
			if (Arg6Expr.Expression.Length > 0)
			{
				value.TryRemove("Arg6", out value2);
			}
		}
	}

	private void AssignArgument(Expr expr, string name)
	{
		expr.Refresh();
		if (expr.Expression.StartsWith("_"))
		{
			SetVariable.SetVariableReference(name, expr.Expression, this.Parent);
			Logger.Info("Call by reference " + name + ", expression = " + expr.Expression.Substring(1));
		}
		else if (expr.Value == double.NegativeInfinity)
		{
			SetVariable.SetVariableReference(name, "@" + expr.StringValue, this.Parent);
			Logger.Info("Call by reference " + name + ", expression = " + expr.StringValue);
		}
		else if (!double.IsNaN(expr.Value))
		{
			new SetVariable(name, expr.ValueString, this.Parent);
			Logger.Info("Call by value " + name + ", expression = " + expr.Expression + " evaluated to " + expr.ValueString);
		}
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		TemplatedSequenceContainer obj = SelectedTemplate ?? throw new SequenceEntityFailedException("Selected Function/Template not found");
		AssignArgument(Arg1Expr, "Arg1");
		AssignArgument(Arg2Expr, "Arg2");
		AssignArgument(Arg3Expr, "Arg3");
		AssignArgument(Arg4Expr, "Arg4");
		AssignArgument(Arg5Expr, "Arg5");
		AssignArgument(Arg6Expr, "Arg6");
		string name = ((ISequenceEntity)obj.Container).Name;
		TemplatedSequenceContainer val = FindTemplate(name);
		if (val == null)
		{
			throw new SequenceEntityFailedException("Can't find template with name: " + name);
		}
		ISequenceContainer clone = (ISequenceContainer)((ICloneable)val.Container).Clone();
		ISequenceContainer obj2 = clone;
		((ISequenceEntity)obj2).Name = ((ISequenceEntity)obj2).Name + ++CallID;
		((DispatcherObject)Application.Current).Dispatcher.Invoke((Action)delegate
		{
			((SequenceContainer)base.Instructions).Items.Clear();
		});
		((DispatcherObject)Application.Current).Dispatcher.Invoke((Action)delegate
		{
			((SequenceContainer)base.Instructions).Items.Add((ISequenceItem)clone);
		});
		foreach (ISequenceItem item in ((SequenceContainer)base.Instructions).Items)
		{
			((IDroppable)item).AttachNewParent((ISequenceContainer)base.Instructions);
		}
		((SequenceContainer)base.Instructions).IsExpanded = true;
		base.IsExpanded = true;
		this.RaisePropertyChanged("IsExpanded");
		Logger.Info("Call, Execute " + ((ISequenceEntity)clone).Name + ", Symbols:");
		if (Symbol.SymbolCache.TryGetValue(this.Parent, out var value))
		{
			foreach (KeyValuePair<string, Symbol> item2 in value)
			{
				Logger.Info(((object)item2.Value).ToString());
			}
		}
		await ((SequenceItem)base.Instructions).Run(progress, token);
	}

	public override void AfterParentChanged()
	{
		((SequenceItem)base.Instructions).AttachNewParent(this.Parent);
		base.Instructions.PseudoParent = (ISequenceEntity)this;
	}

	public override bool Validate()
	{
		if (templateController == null)
		{
			return true;
		}
		List<string> list = new List<string>();
		if (SelectedTemplate == null && TemplateName == null)
		{
			list.Add("A template must be selected!");
		}
		else if (TemplateName != null && SelectedTemplate == null)
		{
			TemplatedSequenceContainer val = FindTemplate(TemplateName);
			if (val != null)
			{
				SelectedTemplate = val;
			}
			else
			{
				list.Add("The specified template '" + TemplateName + "' was not found.");
			}
		}
		else if (SelectedTemplate == null)
		{
			list.Add("The specified template '" + TemplateName + "' was not found.");
		}
		if (templateController.Updated)
		{
			SelectedTemplate = FindTemplate(TemplateName);
			_ = SortedTemplates;
			this.RaisePropertyChanged("SortedTemplates");
		}
		foreach (ISequenceItem item in ((SequenceContainer)base.Instructions).Items)
		{
			IValidatable val2 = (item as IValidatable);
			if (val2 != null)
			{
				val2.Validate();
			}
		}
		Expr.AddExprIssues(list, Arg1Expr, Arg2Expr, Arg3Expr, Arg4Expr, Arg5Expr, Arg6Expr, ResultExpr);
		base.Issues = list;
		return list.Count == 0;
	}

	public override string ToString()
	{
		return $"Category: {this.Category}, Item: {"Call"}, TemplateName: {TemplateName}";
	}
}
