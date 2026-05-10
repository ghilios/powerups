using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Locale;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Equipment;
using NINA.Equipment.Equipment.MyGuider;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Profile.Interfaces;
using Newtonsoft.Json.Linq;

namespace WhenPlugin.When;

/// <summary>Helpers for interacting with PHD2 outside of NINA's built-in mediator (custom commands).</summary>
public class PHD2Support
{
	private static object lockobj = new object();

	private bool _connected;

	private static CancellationTokenSource _clientCTS;

	private static TaskCompletionSource<bool> _tcs;

	private static IPAddress phd2Ip;

	private static bool PHD2Listening = false;

	private static string Phd2AppState = null;

	public bool Connected
	{
		get
		{
			return _connected;
		}
		private set
		{
			lock (lockobj)
			{
				_connected = value;
			}
		}
	}

	private static IGuiderMediator GuiderMediator { get; set; }

	private static IProfileService ProfileService { get; set; }

	private static TcpState GetState(TcpClient tcpClient)
	{
		return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().SingleOrDefault((TcpConnectionInformation x) => x.LocalEndPoint.Equals(tcpClient.Client.LocalEndPoint))?.State ?? TcpState.Unknown;
	}

	private static async Task RunListener()
	{
		if (!((DeviceInfo)((IDeviceMediator<IGuiderVM, IGuiderConsumer, GuiderInfo>)(object)GuiderMediator).GetInfo()).Connected || PHD2Listening)
		{
			return;
		}
		PHD2Listening = true;
		JsonLoadSettings jls = new JsonLoadSettings
		{
			LineInfoHandling = (LineInfoHandling)0,
			CommentHandling = (CommentHandling)0
		};
		_tcs = new TaskCompletionSource<bool>();
		_clientCTS?.Dispose();
		_clientCTS = new CancellationTokenSource();
		_ = ProfileService.ActiveProfile.GuiderSettings.PHD2ServerPort;
		string pHD2ServerUrl = ProfileService.ActiveProfile.GuiderSettings.PHD2ServerUrl;
		try
		{
			phd2Ip = DnsHelper.GetIPHostEntryByName(pHD2ServerUrl, AddressFamily.InterNetwork).AddressList.First();
		}
		catch (Exception ex)
		{
			Logger.Error("Failed to resolve PHD2 server " + pHD2ServerUrl + ": " + ex.Message);
			Notification.ShowError(string.Format(Loc.Instance["LblPhd2ServerHostNotResolved"], pHD2ServerUrl));
			return;
		}
		try
		{
			using TcpClient client = new TcpClient(AddressFamily.InterNetwork)
			{
				NoDelay = true
			};
			await client.ConnectAsync(phd2Ip, ProfileService.ActiveProfile.GuiderSettings.PHD2ServerPort);
			_tcs.TrySetResult(result: true);
			using NetworkStream s = client.GetStream();
			while (GetState(client) != TcpState.CloseWait)
			{
				string message = string.Empty;
				while (s.DataAvailable)
				{
					byte[] response = new byte[1024];
					await s.ReadAsync(response, _clientCTS.Token);
					message += Encoding.ASCII.GetString(response);
				}
				string[] array = message.Split(new string[1] { Environment.NewLine }, StringSplitOptions.None);
				foreach (string text in array)
				{
					if (!string.IsNullOrEmpty(text) && text.StartsWith('{'))
					{
						JObject val = JObject.Parse(text, jls);
						JToken value = val.GetValue("Event");
						if (value != null)
						{
							string? phdevent = ((object)value).ToString();
							Logger.Trace($"PHD2 event received - {val}");
							ProcessEvent(phdevent, val);
						}
					}
				}
				await Task.Delay(TimeSpan.FromMilliseconds(500.0), _clientCTS.Token);
			}
			throw new Exception(Loc.Instance["LblPhd2ServerConnectionLost"]);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex3)
		{
			Logger.Error(ex3);
			Notification.ShowError("PHD2 Error: " + ex3.Message);
			throw;
		}
		finally
		{
			_tcs.TrySetResult(result: false);
			PHD2Listening = false;
		}
	}

	private static void ProcessEvent(string phdevent, JObject message)
	{
		Logger.Info("PHD2: " + phdevent);
		if (phdevent == "CalibrationFailed")
		{
			Logger.Warning("Reason: " + ((object)message.GetValue("Reason")).ToString());
		}
		else if (phdevent == "AppState")
		{
			Phd2AppState = ((object)message.GetValue("State")).ToString();
			Logger.Info("PHD2 AppState: " + Phd2AppState);
		}
	}
}
