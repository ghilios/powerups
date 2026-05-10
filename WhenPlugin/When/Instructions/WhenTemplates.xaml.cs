using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Controls;

namespace WhenPlugin.When;

/// <summary>
/// Resource dictionary providing the data templates for the plugin's
/// instruction UI rows (the When/IfX/Loop/etc. items as they appear inside
/// the Advanced Sequencer). Exported via MEF so NINA's plugin host merges
/// it with its own resources.
/// </summary>
[Export(typeof(ResourceDictionary))]
public partial class WhenTemplates : ResourceDictionary
{
    public WhenTemplates()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Per-row tooltip for the WhenSwitch start/stop button — the message
    /// changes depending on whether the trigger has been paused, run to
    /// completion, or never started.
    /// </summary>
    public void WhenSwitch_StopStartToolTip(object sender, ToolTipEventArgs e)
    {
        var textBlock = (TextBlock)sender;
        var trigger = (WhenUnsafe)textBlock.DataContext;

        if (trigger.Stopped && trigger.InFlight)
        {
            textBlock.ToolTip =
                "When Becomes Unsafe ended with an 'End Sequence' instruction, disabling the trigger. " +
                "This button re-enables that trigger.";
        }
        else if (trigger.Stopped)
        {
            textBlock.ToolTip =
                "Allows the When Becomes Unsafe instructions that you previously paused to continue.";
        }
        else
        {
            textBlock.ToolTip =
                "Pauses the execution of the When Becomes Unsafe instructions.";
        }
    }

    public void ShowConstants(object sender, ToolTipEventArgs e) => Symbol.ShowSymbols(sender);
}
