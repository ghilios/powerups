using System;
using System.ComponentModel.Composition;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Bulk-assigns multiple variables from a single newline-delimited block of name=expression entries.</summary>
[ExportMetadata("Name", "Assign Variables")]
[ExportMetadata("Description", "Assign Variables in For Each loop")]
[ExportMetadata("Icon", "Pen_NoFill_SVG")]
[ExportMetadata("Category", "Powerups (Fun-ctions)")]
[JsonObject(MemberSerialization.OptIn)]
public class AssignVariables : SequenceItem
{
	private string assignments = "";

	public string Assignments
	{
		get
		{
			return assignments;
		}
		protected set
		{
			assignments = value;
			this.RaisePropertyChanged("Assignments");
		}
	}

	[ImportingConstructor]
	public AssignVariables()
	{
	}

	private AssignVariables(AssignVariables cloneMe)
		: base((SequenceItem)cloneMe)
	{
	}

	public override object Clone()
	{
		AssignVariables assignVariables = new AssignVariables();
		assignVariables.Name = this.Name;
		assignVariables.Icon = this.Icon;
		return assignVariables;
	}

	public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token)
	{
		if (!(this.Parent is ForEachList fe))
		{
			throw new SequenceEntityFailedException("Assign Variables is not a child of For Each List");
		}
		_ = fe.Variable;
		_ = fe.ListExpression;
		string text = fe.ValidateArguments();
		if (text != null)
		{
			Logger.Error("Validation failed: " + text);
			Logger.Error("Variable: " + fe.Variable);
			Logger.Error("ListExpression: " + fe.ListExpression);
			throw new SequenceEntityFailedException("Syntax error in Variable/List Expression");
		}
		ISequenceCondition obj = fe.Conditions[0];
		int completedIterations = ((LoopCondition)(((obj is LoopCondition) ? obj : null) ?? throw new SequenceEntityFailedException("No LoopCondition in ForEachList?"))).CompletedIterations;
		try
		{
			string[] exprsList = fe.ETokens[completedIterations].Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			StringBuilder sb = new StringBuilder("Assignments: ");
			for (int vv = 0; vv < fe.VTokens.Length; vv++)
			{
				string text2 = fe.VTokens[vv];
				string text3 = exprsList[vv];
				ResetVariable resetVariable = new ResetVariable();
				resetVariable.AttachNewParent(this.Parent);
				resetVariable.Variable = text2;
				if (!double.TryParse(text3, out var _))
				{
					text3 = "'" + text3 + "'";
				}
				resetVariable.Expr.Expression = text3;
				Logger.Info("ForEach iteration: Variable = " + text2 + ", Expression: " + text3);
				sb.Append(text2 + " = " + text3 + "  ");
				await resetVariable.Execute(progress, token);
			}
			Assignments = sb.ToString();
		}
		catch (Exception ex)
		{
			await this.Parent.Interrupt();
			throw new SequenceEntityFailedException("Exception in AssignVariables: " + ex.Message);
		}
	}

	public override string ToString()
	{
		return "Category: " + this.Category + ", Item: AssignVariables";
	}
}
