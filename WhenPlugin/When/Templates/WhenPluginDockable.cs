using System;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using GalaSoft.MvvmLight.Command;
using RelayCommand = GalaSoft.MvvmLight.Command.RelayCommand;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.SequenceItem;
using NINA.WPF.Base.ViewModel;

namespace WhenPlugin.When;

/// <summary>View-model behind the floating 'Powerups' dock panel; tracks the user's pinned expressions.</summary>
[Export(typeof(IDockableVM))]
public class WhenPluginDockable : DockableVM
{
	private const char EXPR_DIVIDER = '\0';

	private const char EXPR_INTERNAL_DIVIDER = '\u0001';

	private RelayCommand addInstruction;

	private static bool InhibitSave { get; set; } = false;

	public DockableExpr Exp { get; set; }

	public string ExpressionString { get; private set; }

	public static ObservableCollection<DockableExpr> ExpressionList { get; private set; } = new ObservableCollection<DockableExpr>();

	public ICommand AddInstruction
	{
		get
		{
			RelayCommand obj = addInstruction;
			if (obj == null)
			{
				RelayCommand val = new RelayCommand(PerformAddInstruction, false);
				RelayCommand val2 = val;
				addInstruction = val;
				obj = val2;
			}
			return (ICommand)obj;
		}
	}

	[ImportingConstructor]
	public WhenPluginDockable(IProfileService profileService)
		: base(profileService)
	{
		((DockableVM)this).Title = "Powerups Panel";
		ExpressionString = Symbol.WhenPluginObject.DockableExprs;
		BuildExprList();
	}

	private void BuildExprList()
	{
		InhibitSave = true;
		if (Exp == null)
		{
			Exp = new DockableExpr("foo");
			Exp.Evaluate();
		}
		try
		{
			string[] array = ExpressionString.Split('\0');
			foreach (string text in array)
			{
				if (text.Length > 0)
				{
					string[] array2 = text.Split('\u0001');
					DockableExpr dockableExpr = new DockableExpr(array2[0]);
					if (array2.Length > 1)
					{
						dockableExpr.DisplayType = array2[1];
					}
					if (array2.Length > 2)
					{
						dockableExpr.ConversionType = array2[2];
					}
					ExpressionList.Add(dockableExpr);
				}
			}
		}
		finally
		{
			InhibitSave = false;
		}
	}

	public static Task UpdateData()
	{
		ISequenceItem val = null;
		if (ExpressionList.Count > 0)
		{
			val = WhenPlugin.GetRunningItem();
		}
		foreach (DockableExpr expression in ExpressionList)
		{
			ISequenceEntity sequenceEntity = expression.SequenceEntity;
			if (val != null)
			{
				expression.SequenceEntity = (ISequenceEntity)val;
			}
			expression.Refresh();
			if (val != null)
			{
				expression.SequenceEntity = sequenceEntity;
			}
		}
		return Task.CompletedTask;
	}

	public static void SaveDockableExprs()
	{
		if (InhibitSave)
		{
			return;
		}
		int num = 0;
		StringBuilder stringBuilder = new StringBuilder();
		foreach (DockableExpr expression in ExpressionList)
		{
			stringBuilder.Append(expression.Expression);
			stringBuilder.Append('\u0001');
			stringBuilder.Append(expression.DisplayType);
			stringBuilder.Append('\u0001');
			stringBuilder.Append(expression.ConversionType);
			stringBuilder.Append('\0');
			num++;
		}
		Logger.Info("SaveDockableExprs saving " + num + " Exprs");
		Symbol.WhenPluginObject.DockableExprs = stringBuilder.ToString();
	}

	public static void RemoveExpr(DockableExpr e)
	{
		ExpressionList.Remove(e);
		SaveDockableExprs();
	}

	private void PerformAddInstruction()
	{
		ExpressionList.Add(new DockableExpr("New"));
		SaveDockableExprs();
	}
}
