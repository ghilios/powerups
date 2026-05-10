using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Serilog.Core;
using Serilog.Events;

// NINA.Core.Utility.Logger and Serilog.Core.Logger collide. WhenPlugin.When
// also defines a sibling `Log` instruction type that shadows Serilog.Log here,
// so we alias both explicitly.
using NinaLogger = NINA.Core.Utility.Logger;
using SerilogLog = Serilog.Log;

namespace WhenPlugin.When;

/// <summary>
/// Tiny logging shim used by Sequencer Powerups internally. Routes debug
/// messages either to Serilog (if NINA's host has lowered the global
/// minimum level to <see cref="LogEventLevel.Debug"/>) or to NINA's own
/// <c>Logger.Info</c> stream as a fallback so the messages still reach the
/// NINA log file.
/// </summary>
public class SPLogger
{
    public enum Level
    {
        INFO,
        DEBUG,
        ERROR
    }

    /// <summary>Local override for the Powerups debug stream.</summary>
    public static Level LogLevel;

    private const string MessageTemplate = "{source}|{member}|{line}|{message}";

    /// <summary>
    /// Reflection handle to NINA.Logger's private <c>levelSwitch</c> field
    /// (a Serilog <see cref="LoggingLevelSwitch"/>). Cached because reflection
    /// against a type's static field is far more expensive than a single
    /// pointer dereference.
    /// </summary>
    private static FieldInfo LevelSwitchField;

    public static void Debug(string message,
                              [CallerMemberName] string memberName = "",
                              [CallerFilePath] string sourceFilePath = "",
                              [CallerLineNumber] int lineNumber = 0)
    {
        if (LevelSwitchField is null)
        {
            LevelSwitchField = typeof(NinaLogger).GetField(
                "levelSwitch",
                BindingFlags.Static | BindingFlags.NonPublic);
        }

        // If NINA's logger has its global level switch set to Debug, route
        // through the structured-template Serilog pipeline so the source
        // location lands in the log nicely separated.
        if (LevelSwitchField is not null
            && ((LoggingLevelSwitch)LevelSwitchField.GetValue(null)).MinimumLevel == LogEventLevel.Debug)
        {
            SerilogLog.Debug(
                MessageTemplate,
                Path.GetFileName(sourceFilePath),
                memberName,
                lineNumber,
                message);
        }
        else if (LogLevel == Level.DEBUG)
        {
            // Fallback: NINA's logger is at Info or above, but the user has
            // explicitly opted in to Powerups debug output.
            NinaLogger.Info(
                $"{message} from {memberName} [{Path.GetFileName(sourceFilePath)}:{lineNumber}]");
        }
    }

    public static void Warn(string msg)
    {
    }

    public static void Error(string msg)
    {
    }
}
