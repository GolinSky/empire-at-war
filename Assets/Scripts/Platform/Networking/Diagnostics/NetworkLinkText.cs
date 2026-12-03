using System.Globalization;
using Steamworks;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>One readable line per network link for the network stats log.</summary>
    public static class NetworkLinkText
    {
        public static string FormatLink(in NetworkLinkSample link)
        {
            string rtt = $"{link.Label}: rtt {link.RttMs.ToString("0", CultureInfo.InvariantCulture)} ms";
            if (!link.HasSteam) return rtt + ", no Steam link status (direct IP)";
            SteamNetConnectionRealTimeStatus_t status = link.Status;
            return rtt + string.Format(CultureInfo.InvariantCulture,
                ", Steam ping {0} ms, quality {1:0.###}/{2:0.###}, out {3:0.0} KiB/s, in {4:0.0} KiB/s, rate {5:0} KiB/s, pending rel {6} B / unrel {7} B, unacked {8} B, queue {9:0.0} ms",
                status.m_nPing, status.m_flConnectionQualityLocal, status.m_flConnectionQualityRemote,
                status.m_flOutBytesPerSec / 1024f, status.m_flInBytesPerSec / 1024f,
                status.m_nSendRateBytesPerSecond / 1024f, status.m_cbPendingReliable, status.m_cbPendingUnreliable,
                status.m_cbSentUnackedReliable, status.m_usecQueueTime.m_SteamNetworkingMicroseconds / 1000.0);
        }
    }
}
