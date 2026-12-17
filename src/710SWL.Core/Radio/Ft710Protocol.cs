using System.Globalization;
using System.IO.Ports;
using System.Runtime.InteropServices;

namespace FT710Monitor.Core.Radio
{
    public static class Ft710Protocol
    {
        public const long MinFreqHz = 30_000;      // 30 kHz (FT-710 minimum RX)
        public const long MaxFreqHz = 75_000_000;  // 75 MHz (FT-710 maximum RX)
        public const double MinFreqKhz = MinFreqHz / 1000.0;

        public static string GetDefaultModeForFrequency(long freqHz)
        {
            if ((freqHz >= 1_800_000 && freqHz <= 2_000_000) ||   // 160m
                (freqHz >= 3_500_000 && freqHz <= 4_000_000) ||   // 80m
                (freqHz >= 7_000_000 && freqHz <= 7_300_000))     // 40m
            {
                return "LSB";
            }

            if ((freqHz >= 5_330_000 && freqHz <= 5_410_000) ||   // 60m
                (freqHz >= 10_100_000 && freqHz <= 10_150_000) || // 30m
                (freqHz >= 14_000_000 && freqHz <= 14_350_000) || // 20m
                (freqHz >= 18_068_000 && freqHz <= 18_168_000) || // 17m
                (freqHz >= 21_000_000 && freqHz <= 21_450_000) || // 15m
                (freqHz >= 24_890_000 && freqHz <= 24_990_000) || // 12m
                (freqHz >= 28_000_000 && freqHz <= 29_700_000) || // 10m
                (freqHz >= 50_000_000 && freqHz <= 54_000_000))   // 6m
            {
                return "USB";
            }

            return "AM";
        }

        public static string FormatFt710Frequency(long freqHz)
        {
            long clamped = Math.Clamp(freqHz, 0, 99_999_999);
            string d = clamped.ToString("D8", CultureInfo.InvariantCulture);
            return $"{d[..2]}.{d.Substring(2, 3)}.{d.Substring(5, 3)}";
        }

        public static char? EncodeYaesuMode(string mode) => (mode ?? "").Trim().ToUpperInvariant() switch
        {
            "LSB" => '1',
            "USB" => '2',
            "CW-U" or "CW" => '3',
            "FM" => '4',
            "AM" => '5',
            "RTTY-L" => '6',
            "CW-L" => '7',
            "DATA-L" => '8',
            "RTTY-U" => '9',
            "DATA-FM" => 'A',
            "FM-N" => 'B',
            "DATA-U" => 'C',
            "AM-N" => 'D',
            "PSK" => 'E',
            "DATA-FM-N" => 'F',
            _ => null
        };

        public static string DecodeYaesuMode(char code) => char.ToUpperInvariant(code) switch
        {
            '1' => "LSB",
            '2' => "USB",
            '3' => "CW-U",
            '4' => "FM",
            '5' => "AM",
            '6' => "RTTY-L",
            '7' => "CW-L",
            '8' => "DATA-L",
            '9' => "RTTY-U",
            'A' => "DATA-FM",
            'B' => "FM-N",
            'C' => "DATA-U",
            'D' => "AM-N",
            'E' => "PSK",
            'F' => "DATA-FM-N",
            _ => "USB"
        };

        /// <summary>
        /// Returns available serial ports ordered with USB-UART ports first on Linux/macOS.
        /// </summary>
        public static string[] GetOrderedSerialPorts()
        {
            string[] ports = SerialPort.GetPortNames();

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                return ports
                    .OrderBy(p => p.StartsWith("/dev/ttyUSB", StringComparison.Ordinal) ? 0
                                : p.StartsWith("/dev/ttyACM", StringComparison.Ordinal) ? 1
                                : 2)
                    .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return ports
                    .Where(p => !p.StartsWith("/dev/tty.", StringComparison.Ordinal))
                    .OrderBy(p => p.Contains("SLAB_USBtoUART", StringComparison.OrdinalIgnoreCase) ? 0
                                : p.Contains("usbserial", StringComparison.OrdinalIgnoreCase) ? 1
                                : 2)
                    .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }

            return ports.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
}
