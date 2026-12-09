using System;
using System.Linq;
using System.Net.NetworkInformation;
using CradleLoader.UI;
using CradleNoels.Localization;
using CradleNoels.Title;

namespace CradleNoels.Host
{
    /// <summary>
    /// Settings used to open the room panel.
    /// </summary>
    public sealed class HostConfigViewModel : CuiViewModel
    {
        /// <summary>Default port, the same as before.</summary>
        public const int DefaultPort = 47210;
        public const int DefaultKickPingThresholdMs = 600;

        private int port = DefaultPort;
        private string password = "";
        private int kickPingThresholdMs = DefaultKickPingThresholdMs;
        private string status = "";

        public HostConfigViewModel()
        {
            CreateCommand = new CuiCommand(Create);
            BackCommand = new CuiCommand(TitleFlow.BackFromHostConfig);
        }

        /// <summary>Port the room listens on, 1..65535.</summary>
        public int Port
        {
            get => port;
            set => Set(ref port, Math.Max(1, Math.Min(65535, value)));
        }

        public string Password
        {
            get => password;
            set => Set(ref password, value ?? "");
        }

        public int KickPingThresholdMs
        {
            get => kickPingThresholdMs;
            set => Set(ref kickPingThresholdMs, Math.Max(1, value));
        }

        /// <summary>Error from the last attempt to create a room.</summary>
        public string Status
        {
            get => status;
            internal set => Set(ref status, value);
        }

        public CuiCommand CreateCommand { get; }

        /// <summary>Back to the host/client page.</summary>
        public CuiCommand BackCommand { get; }

        internal event Action<HostRoomSettings> RoomCreated;

        public void Create()
        {
            if (IsPortBusy(Port))
            {
                Status = CradleNoelsText.cradlenoels_host_status_port_busy.Replace("&1", Port.ToString());
                return;
            }
            Status = "";
            RoomCreated?.Invoke(new HostRoomSettings(Port, Password, KickPingThresholdMs));
        }

        /// <summary>Whether a TCP or UDP listener on this machine already uses the port.</summary>
        public static bool IsPortBusy(int port)
        {
            IPGlobalProperties properties = IPGlobalProperties.GetIPGlobalProperties();
            return properties.GetActiveTcpListeners().Any(e => e.Port == port)
                || properties.GetActiveUdpListeners().Any(e => e.Port == port);
        }
    }

    internal sealed class HostRoomSettings
    {
        internal HostRoomSettings(int port, string password, int kickPingThresholdMs)
        {
            Port = port;
            Password = password;
            KickPingThresholdMs = kickPingThresholdMs;
        }

        internal int Port { get; }
        internal string Password { get; }
        internal int KickPingThresholdMs { get; }

        internal bool ShouldKickForPing(int pingMs) => pingMs > KickPingThresholdMs;
    }
}
