using System.Runtime.InteropServices;
using System.Text;
using FT710Monitor.Core.Radio;
using FT710Monitor.Core.Updates;

namespace FT710Monitor.Core.Diagnostics
{
    public static class DebugLog
    {
        private const int MaxEntries = 150;
        private static readonly object Sync = new();
        private static readonly Queue<string> Entries = new();

        public static void Log(string category, string message)
        {
            string line = $"[{DateTime.UtcNow:HH:mm:ss}Z] [{category}] {message}";
            lock (Sync)
            {
                Entries.Enqueue(line);
                while (Entries.Count > MaxEntries)
                    Entries.Dequeue();
            }
        }

        public static string[] GetRecentLines()
        {
            lock (Sync)
            {
                return Entries.ToArray();
            }
        }

        public static string BuildDiagnosticReport(
            string catStatus,
            string selectedPort,
            string baudRate,
            bool autoConnect,
            string scheduleInfo,
            int scheduleCount)
        {
            var sb = new StringBuilder();
            sb.AppendLine("### Describe the issue");
            sb.AppendLine("<!-- Please describe what happened and how to reproduce it -->");
            sb.AppendLine();
            sb.AppendLine("### Environment");
            sb.AppendLine($"- **App Version:** v{AppUpdater.GetCurrentVersionString()}");
            sb.AppendLine($"- **OS:** {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})");
            sb.AppendLine($"- **.NET Runtime:** {Environment.Version}");
            sb.AppendLine($"- **CAT Status:** {catStatus}");
            sb.AppendLine($"- **Selected Port / Baud:** {(string.IsNullOrEmpty(selectedPort) ? "(none)" : selectedPort)} @ {baudRate} (AutoConnect={autoConnect})");
            sb.AppendLine($"- **Schedule:** {scheduleInfo} ({scheduleCount:N0} entries)");
            sb.AppendLine();

            sb.AppendLine("### Detected Serial Ports");
            try
            {
                var ports = Ft710Protocol.GetSerialPortCandidates(probeCat: false);
                if (ports.Count == 0)
                {
                    sb.AppendLine("- (none detected)");
                }
                else
                {
                    foreach (var p in ports)
                        sb.AppendLine($"- `{p.DisplayLabel}`{(p.IsEnhanced ? " [Enhanced]" : "")}");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"- Error enumerating ports: {ex.Message}");
            }

            sb.AppendLine();
            sb.AppendLine("### Recent Log");
            sb.AppendLine("```text");
            var lines = GetRecentLines();
            if (lines.Length == 0)
                sb.AppendLine("(no log entries)");
            else
                foreach (string line in lines.TakeLast(80))
                    sb.AppendLine(line);
            sb.AppendLine("```");

            return sb.ToString();
        }

        public static string BuildGitHubIssueUrl(string report)
        {
            const string baseUrl = "https://github.com/WS4ASE/710-SWL/issues/new";
            string title = Uri.EscapeDataString($"[Bug] 710 SWL v{AppUpdater.GetCurrentVersionString()}");

            // Keep URL safely under ~6000 chars for browser/OS limits
            string trimmed = report.Length > 3500
                ? report[..3500] + "\n...\n(Full report copied to clipboard — paste here if needed)"
                : report;

            string body = Uri.EscapeDataString(trimmed);
            return $"{baseUrl}?title={title}&body={body}";
        }
    }
}
