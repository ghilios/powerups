using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model;
using NINA.Core.Utility;

namespace WhenPlugin.When;

/// <summary>Internal helper that invokes a Windows process and pipes its stdin/stdout/stderr.</summary>
public class ExternalCommandExecutor
{
	private IProgress<ApplicationStatus> progress;

	public ExternalCommandExecutor(IProgress<ApplicationStatus> progress)
	{
		this.progress = progress;
	}

	public async Task<int> RunSequenceCompleteCommandTask(string sequenceCompleteCommand, CancellationToken ct)
	{
		if (!CommandExists(sequenceCompleteCommand))
		{
			Logger.Error("Command not found: " + sequenceCompleteCommand);
			return int.MinValue;
		}
		try
		{
			string comandFromString = GetComandFromString(sequenceCompleteCommand);
			string argumentsFromString = GetArgumentsFromString(sequenceCompleteCommand);
			Logger.Info("Running - " + comandFromString);
			SetEnvironmentVariableValue("NINAESRC", int.MinValue.ToString(), EnvironmentVariableTarget.User);
			Process process = new Process();
			process.StartInfo.FileName = comandFromString;
			process.StartInfo.UseShellExecute = true;
			process.StartInfo.RedirectStandardOutput = false;
			process.StartInfo.RedirectStandardError = false;
			process.EnableRaisingEvents = true;
			process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
			{
				if (!string.IsNullOrWhiteSpace(e.Data))
				{
					StatusUpdate("External Command", e.Data);
					Logger.Info("STDOUT: " + e.Data);
				}
			};
			process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
			{
				if (!string.IsNullOrWhiteSpace(e.Data))
				{
					StatusUpdate("External Command", e.Data);
					Logger.Error("STDERR: " + e.Data);
				}
			};
			if (argumentsFromString != null)
			{
				process.StartInfo.Arguments = argumentsFromString;
			}
			SPLogger.Debug($"Starting process '{comandFromString}' with args '{argumentsFromString}'");
			process.Start();
			await process.WaitForExitAsync(ct);
			int environmentVariableValue = GetEnvironmentVariableValue("NINAESRC", EnvironmentVariableTarget.User);
			if (environmentVariableValue == int.MinValue)
			{
				return process.ExitCode;
			}
			return environmentVariableValue;
		}
		catch (Exception ex)
		{
			Logger.Error("Error running command " + sequenceCompleteCommand + ": " + ex.Message, ex);
		}
		finally
		{
			StatusUpdate("ExternalCommand", "");
		}
		return int.MinValue;
	}

	private void StatusUpdate(string src, string data)
	{
		progress?.Report(new ApplicationStatus
		{
			Source = src,
			Status = data
		});
	}

	public static bool CommandExists(string commandLine)
	{
		try
		{
			return new FileInfo(GetComandFromString(commandLine)).Exists;
		}
		catch (Exception ex)
		{
			Logger.Trace(ex.Message);
		}
		return false;
	}

	public static string GetComandFromString(string commandLine)
	{
		return ParseArguments(commandLine)[0].Replace("\"", "").Trim() ?? "";
	}

	public static string GetArgumentsFromString(string commandLine)
	{
		string[] array = ParseArguments(commandLine);
		if (array.Length > 1)
		{
			return string.Join(" ", new List<string>(array).GetRange(1, array.Length - 1).ToArray());
		}
		return null;
	}

	public static string[] ParseArguments(string commandLine)
	{
		char[] array = commandLine.ToCharArray();
		bool flag = false;
		for (int i = 0; i < array.Length; i++)
		{
			if (array[i] == '"')
			{
				flag = !flag;
			}
			if (!flag && array[i] == ' ')
			{
				array[i] = '\n';
			}
		}
		return new string(array).Split('\n');
	}

	private static int GetEnvironmentVariableValue(string variableName, EnvironmentVariableTarget target)
	{
		string environmentVariable = Environment.GetEnvironmentVariable(variableName, EnvironmentVariableTarget.User);
		SPLogger.Debug("ES+ environment variable NINAESRC value '" + environmentVariable + "'");
		if (environmentVariable != int.MinValue.ToString())
		{
			return int.Parse(environmentVariable);
		}
		return int.MinValue;
	}

	private static void SetEnvironmentVariableValue(string variableName, string variableValue, EnvironmentVariableTarget target)
	{
		Environment.SetEnvironmentVariable(variableName, variableValue, target);
	}
}
