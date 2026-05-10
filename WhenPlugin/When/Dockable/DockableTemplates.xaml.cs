using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NINA.Core.Utility;
using NINA.Sequencer.DragDrop;

namespace WhenPlugin.When;

/// <summary>
/// Resource dictionary that provides the data templates and event handlers
/// for the "Powerups" dockable panel — the panel that lists user-pinned
/// expressions/variables in NINA's main window. Exported as a
/// <see cref="ResourceDictionary"/> via MEF so NINA's plugin host merges it.
/// </summary>
/// <remarks>
/// This file owns the drag-and-drop reordering of the pinned-expression list
/// and the inline edit popup. The drag visual is rendered by an undecorated
/// transparent <see cref="Window"/> that follows the cursor via
/// <c>GetCursorPos</c> from user32.
/// </remarks>
[Export(typeof(ResourceDictionary))]
public partial class DockableTemplates : ResourceDictionary
{
    /// <summary>Tracks the floating drag-preview window while a row is being moved.</summary>
    private Window _dragdropWindow;

    /// <summary>
    /// Saved background of the drop target so we can restore it after a
    /// drag operation completes (or the cursor leaves the row).
    /// </summary>
    public Brush OldBackground { get; private set; }

    public DockableTemplates()
    {
        InitializeComponent();
    }

    // ---- Tooltip handlers --------------------------------------------------

    public void OpenTooltip(object sender, ToolTipEventArgs e)
    {
        ((DockableExpr)((TextBlock)sender).DataContext).IsOpen = true;
        e.Handled = true;
    }

    // ---- Display/conversion radio-button handlers -------------------------

    public void CheckDisplay(object sender, RoutedEventArgs e)
    {
        var rb = (RadioButton)sender;
        var expr = (DockableExpr)rb.DataContext;
        expr.DisplayType = (string)rb.Content;
        Logger.Info($"Checked display box: {expr.DisplayType}");
    }

    public void CheckConversion(object sender, RoutedEventArgs e)
    {
        var rb = (RadioButton)sender;
        var expr = (DockableExpr)rb.DataContext;
        expr.ConversionType = (string)rb.Content;
        Logger.Info($"Checked conversion box: {expr.ConversionType}");
    }

    // ---- Row commands -----------------------------------------------------

    public void DeleteExpr(object sender, RoutedEventArgs e)
    {
        WhenPluginDockable.RemoveExpr((DockableExpr)((Button)sender).DataContext);
    }

    public void EditExpr(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Parent is not Grid grid) return;
        if (grid.DataContext is not Expr expr) return;
        if (grid.FindName("popup") is not Popup popup) return;

        if (popup.FindName("newvalue") is TextBox textBox)
            textBox.Text = expr.Value.ToString();

        popup.IsOpen = true;
    }

    public void PopupMouseLeave(object sender, MouseEventArgs e)
    {
        ((Popup)sender).IsOpen = false;
    }

    public void PopupKeyDown(object sender, KeyEventArgs e)
    {
        // Key.Enter == 6 in the WPF Key enum.
        if (e.Key != Key.Enter) return;

        // Walk up TextBox -> StackPanel -> Border -> Popup to commit the edit.
        var popup = ((((FrameworkElement)sender).Parent as StackPanel)?.Parent as Border)?.Parent as Popup;
        if (popup is null) return;

        popup.IsOpen = false;

        if (popup.Parent is Grid { DataContext: Expr expr })
        {
            string text = ((TextBox)sender).Text;
            var symbol = Symbol.FindSymbol(expr.Expression, ((IDroppable)expr.SequenceEntity).Parent);
            if (symbol is not null)
            {
                symbol.Definition = text;
                symbol.Expr.Evaluate();
                Logger.Info($"Setting {expr.Expression} to {text} in Powerups Panel");
            }
        }
    }

    // ---- Drag-and-drop reordering ----------------------------------------

    public void DragFeedback(object sender, GiveFeedbackEventArgs e)
    {
    }

    public void DropExpr(object sender, DragEventArgs e)
    {
        // Restore the highlight on the row we were hovering over.
        if (e.Source is TextBlock tb && tb.DataContext is DockableExpr && tb.Parent is Grid hoveredGrid)
        {
            hoveredGrid.Opacity = 1.0;
            hoveredGrid.Background = OldBackground;
        }

        if (((FrameworkElement)sender).DataContext is not Expr targetExpr) return;

        ObservableCollection<DockableExpr> list = WhenPluginDockable.ExpressionList;

        // Find the drop target's index.
        int targetIndex = -1;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == targetExpr) targetIndex = i;
        }
        if (targetIndex < 0) return;

        // Source index encoded in the drag payload as a stringified int.
        int sourceIndex = int.Parse((string)e.Data.GetData(DataFormats.StringFormat));
        if (targetIndex == sourceIndex) return;

        // Shift items toward the gap left by the source so the moved item
        // appears at targetIndex without doing a full sort.
        DockableExpr moving = list[sourceIndex];
        if (targetIndex > sourceIndex)
        {
            for (int i = sourceIndex + 1; i <= targetIndex; i++)
                list[i - 1] = list[i];
        }
        else
        {
            for (int i = sourceIndex - 1; i >= targetIndex; i--)
                list[i + 1] = list[i];
        }
        list[targetIndex] = moving;

        WhenPluginDockable.SaveDockableExprs();
        Logger.Info($"Item {sourceIndex} dropped at {((FrameworkElement)sender).DataContext}");
    }

    public void DragEnter(object sender, DragEventArgs e)
    {
        if (e.Source is TextBlock tb && tb.DataContext is DockableExpr && tb.Parent is Grid grid)
        {
            OldBackground = grid.Background;
            grid.Background = new SolidColorBrush(Colors.LightBlue);
            grid.Opacity = 0.75;
        }
        Logger.Info("Enter");
    }

    public void DragLeave(object sender, DragEventArgs e)
    {
        if (e.Source is TextBlock tb && tb.DataContext is DockableExpr && tb.Parent is Grid grid)
        {
            grid.Opacity = 1.0;
            grid.Background = OldBackground;
        }
        Logger.Info("Leave");
    }

    private void PreviewDragOver(object sender, DragEventArgs e) => e.Handled = true;

    private void MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (sender is not FrameworkElement fe || fe.Parent is not Grid rowGrid) return;

        // Find the row's position in the dockable list.
        int sourceIndex = 0;
        bool found = false;
        foreach (DockableExpr expression in WhenPluginDockable.ExpressionList)
        {
            if (expression == rowGrid.DataContext) { found = true; break; }
            sourceIndex++;
        }
        if (!found)
        {
            Logger.Warning("WTF?");
            return;
        }

        e.Handled = true;
        var data = new DataObject();
        data.SetData(sourceIndex.ToString());
        Logger.Info($"Dragging item #{sourceIndex}");

        // Find the TextBox child that visually represents the row so the
        // drag preview window can mirror it.
        TextBox dragElement = null;
        foreach (UIElement child in rowGrid.Children)
        {
            if (child is TextBox tb) { dragElement = tb; break; }
        }

        CreateDragDropWindow(dragElement);
        DragDrop.AddQueryContinueDragHandler(rowGrid, DragContinueHandler);
        DragDrop.AddGiveFeedbackHandler(rowGrid, DragFeedbackHandler);
        DragDrop.DoDragDrop(rowGrid, data, DragDropEffects.Move);
    }

    private void CreateDragDropWindow(Visual dragElement)
    {
        _dragdropWindow = new Window
        {
            WindowStyle = WindowStyle.None,
            Opacity = 0.7,
            AllowsTransparency = true,
            AllowDrop = false,
            Background = Brushes.Transparent,
            IsHitTestVisible = false,
            SizeToContent = SizeToContent.WidthAndHeight,
            Topmost = true,
            ShowInTaskbar = false
        };

        var content = new Rectangle
        {
            Width = ((FrameworkElement)dragElement).ActualWidth,
            Height = ((FrameworkElement)dragElement).ActualHeight,
            Fill = new VisualBrush(dragElement)
        };

        _dragdropWindow.Content = content;

        // Position the preview window under the cursor; we update it during
        // the drag inside DragContinueHandler.
        var pt = default(Win32Point);
        GetCursorPos(ref pt);
        _dragdropWindow.Left = pt.X;
        _dragdropWindow.Top = pt.Y;
        _dragdropWindow.Show();
    }

    public void DragFeedbackHandler(object sender, GiveFeedbackEventArgs e)
    {
        Mouse.SetCursor(Cursors.Hand);
        e.Handled = true;
    }

    public void DragContinueHandler(object sender, QueryContinueDragEventArgs e)
    {
        // Mouse button was released → drag is over.
        if (e.Action == DragAction.Continue && e.KeyStates != DragDropKeyStates.LeftMouseButton)
        {
            _dragdropWindow.Close();
            return;
        }

        // Otherwise, follow the cursor.
        var pt = default(Win32Point);
        GetCursorPos(ref pt);
        _dragdropWindow.Left = pt.X + 10;
        _dragdropWindow.Top = pt.Y + 10;
    }

    /// <summary>POINT struct for the user32 GetCursorPos pinvoke.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Win32Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(ref Win32Point pt);
}
