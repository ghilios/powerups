using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using Newtonsoft.Json;

namespace WhenPlugin.When;

/// <summary>Defines or updates a session-level variable visible to every container.</summary>
[ExportMetadata("Name", "Global Variable")]
[ExportMetadata("Description", "Creates a global Variable whose numeric value can be used in various instructions")]
[ExportMetadata("Icon", "VariableSVG")]
[ExportMetadata("Category", "Powerups (Expressions)")]
[Export(typeof(ISequenceItem))]
[JsonObject(MemberSerialization.OptIn)]
public class SetGlobalVariable : SetVariable
{
	[ImportingConstructor]
	public SetGlobalVariable()
	{
		base.IsGlobalVariable = true;
		base.OriginalExpr = new Expr((ISequenceEntity)Symbol.GlobalVariables);
	}

	public SetGlobalVariable(SetGlobalVariable copyMe)
		: base(copyMe)
	{
		if (copyMe != null)
		{
			base.IsGlobalVariable = true;
		}
	}

	public SetGlobalVariable(string id, string def, ISequenceContainer parent)
	{
		SetGlobalVariable setGlobalVariable = new SetGlobalVariable();
		setGlobalVariable.AttachNewParent(parent);
		setGlobalVariable.Identifier = id;
		setGlobalVariable.Definition = def;
		setGlobalVariable.Executed = true;
	}

	public override object Clone()
	{
		SetGlobalVariable setGlobalVariable = new SetGlobalVariable(this);
		setGlobalVariable.Identifier = base.Identifier;
		setGlobalVariable.Definition = base.Definition;
		setGlobalVariable.OriginalExpr = new Expr(base.OriginalExpr);
		setGlobalVariable.OriginalExpr.Type = "Any";
		return setGlobalVariable;
	}

	public override string ToString()
	{
		if (base.Expr != null)
		{
			DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(48, 4);
			defaultInterpolatedStringHandler.AppendLiteral("Global Variable: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Identifier);
			defaultInterpolatedStringHandler.AppendLiteral(", Definition: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Definition);
			defaultInterpolatedStringHandler.AppendLiteral(", Parent ");
			ISequenceContainer parent = this.Parent;
			defaultInterpolatedStringHandler.AppendFormatted((parent != null) ? ((ISequenceEntity)parent).Name : null);
			defaultInterpolatedStringHandler.AppendLiteral(", Expr: ");
			defaultInterpolatedStringHandler.AppendFormatted(base.Expr);
			return defaultInterpolatedStringHandler.ToStringAndClear();
		}
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(51, 3);
		defaultInterpolatedStringHandler2.AppendLiteral("Global Variable: ");
		defaultInterpolatedStringHandler2.AppendFormatted(base.Identifier);
		defaultInterpolatedStringHandler2.AppendLiteral(", Definition: ");
		defaultInterpolatedStringHandler2.AppendFormatted(base.Definition);
		defaultInterpolatedStringHandler2.AppendLiteral(", Parent ");
		ISequenceContainer parent2 = this.Parent;
		defaultInterpolatedStringHandler2.AppendFormatted((parent2 != null) ? ((ISequenceEntity)parent2).Name : null);
		defaultInterpolatedStringHandler2.AppendLiteral(" Expr: null");
		return defaultInterpolatedStringHandler2.ToStringAndClear();
	}
}
