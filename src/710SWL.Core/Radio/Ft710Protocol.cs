using System;
using System.Collections.Generic;
using System.Globalization;
using Swl710.Core.Models;

namespace Swl710.Core.Radio
{
    public static class Ft710Protocol
    {
        public const long MinFreqHz = 30_000;      // 30 kHz (FT-710 minimum RX)
        public const long MaxFreqHz = 75_000_000;  // 75 MHz (FT-710 maximum RX)

        public static readonly IReadOnlyList<BandDefinition> SwlBands = new BandDefinition[]
        {
            new("SWL", "MW",   null,  1_000_000,    530_000,  1_700_000, "AM", "Medium Wave (530–1700 kHz, AM)"),
            new("SWL", "120m", null,  2_300_000,  2_300_000,  2_495_000, "AM", "120m Broadcast Band (2300–2495 kHz, AM)"),
            new("SWL", "90m",  null,  3_200_000,  3_200_000,  3_400_000, "AM", "90m Broadcast Band (3200–3400 kHz, AM)"),
            new("SWL", "75m",  null,  3_900_000,  3_900_000,  4_000_000, "AM", "75m Broadcast Band (3900–4000 kHz, AM)"),
            new("SWL", "60m",  null,  4_750_000,  4_750_000,  5_060_000, "AM", "60m Tropical Band (4750–5060 kHz, AM)"),
            new("SWL", "49m",  null,  5_900_000,  5_900_000,  6_200_000, "AM", "49m Broadcast Band (5900–6200 kHz, AM)"),
            new("SWL", "41m",  null,  7_200_000,  7_200_000,  7_450_000, "AM", "41m Broadcast Band (7200–7450 kHz, AM)"),
            new("SWL", "31m",  null,  9_400_000,  9_400_000,  9_900_000, "AM", "31m Broadcast Band (9400–9900 kHz, AM)"),
            new("SWL", "25m",  null, 11_600_000, 11_600_000, 12_100_000, "AM", "25m Broadcast Band (11600–12100 kHz, AM)"),
            new("SWL", "22m",  null, 13_570_000, 13_570_000, 13_870_000, "AM", "22m Broadcast Band (13570–13870 kHz, AM)"),
            new("SWL", "19m",  null, 15_100_000, 15_100_000, 15_800_000, "AM", "19m Broadcast Band (15100–15800 kHz, AM)"),
            new("SWL", "16m",  null, 17_480_000, 17_480_000, 17_900_000, "AM", "16m Broadcast Band (17480–17900 kHz, AM)"),
            new("SWL", "15m",  null, 18_900_000, 18_900_000, 19_020_000, "AM", "15m Broadcast Band (18900–19020 kHz, AM)"),
            new("SWL", "13m",  null, 21_450_000, 21_450_000, 21_850_000, "AM", "13m Broadcast Band (21450–21850 kHz, AM)"),
            new("SWL", "11m",  null, 25_670_000, 25_670_000, 26_100_000, "AM", "11m Broadcast Band (25670–26100 kHz, AM)")
        };

        public static readonly IReadOnlyList<BandDefinition> HamBands = new BandDefinition[]
        {
            new("HAM", "160m", "00",  1_840_000,  1_800_000,  2_000_000, "LSB", "160m Amateur Band (FT-710 CAT: BS00;)"),
            new("HAM", "80m",  "01",  3_573_000,  3_500_000,  4_000_000, "LSB", "80m Amateur Band (FT-710 CAT: BS01;)"),
            new("HAM", "60m",  "02",  5_357_000,  5_300_000,  5_450_000, "USB", "60m Amateur Band (FT-710 CAT: BS02;)"),
            new("HAM", "40m",  "03",  7_074_000,  7_000_000,  7_300_000, "LSB", "40m Amateur Band (FT-710 CAT: BS03;)"),
            new("HAM", "30m",  "04", 10_136_000, 10_100_000, 10_150_000, "USB", "30m Amateur Band (FT-710 CAT: BS04;)"),
            new("HAM", "20m",  "05", 14_074_000, 14_000_000, 14_350_000, "USB", "20m Amateur Band (FT-710 CAT: BS05;)"),
            new("HAM", "17m",  "06", 18_100_000, 18_068_000, 18_168_000, "USB", "17m Amateur Band (FT-710 CAT: BS06;)"),
            new("HAM", "15m",  "07", 21_074_000, 21_000_000, 21_450_000, "USB", "15m Amateur Band (FT-710 CAT: BS07;)"),
            new("HAM", "12m",  "08", 24_915_000, 24_890_000, 24_990_000, "USB", "12m Amateur Band (FT-710 CAT: BS08;)"),
            new("HAM", "10m",  "09", 28_074_000, 28_000_000, 29_700_000, "USB", "10m Amateur Band (FT-710 CAT: BS09;)"),
            new("HAM", "6m",   "10", 50_313_000, 50_000_000, 54_000_000, "USB", "6m Amateur Band (FT-710 CAT: BS10;)"),
            new("HAM", "GEN",  "11", 10_000_000,          0,          0, "AM",  "General Coverage Band (FT-710 CAT: BS11;)")
        };

        public static readonly IReadOnlyList<ModeDefinition> Modes = new ModeDefinition[]
        {
            new('5', "AM",      "Set active VFO to AM"),
            new('D', "AM-N",    "Set active VFO to AM Narrow"),
            new('1', "LSB",     "Set active VFO to Lower Sideband"),
            new('2', "USB",     "Set active VFO to Upper Sideband"),
            new('3', "CW-U",    "Set active VFO to CW-USB"),
            new('7', "CW-L",    "Set active VFO to CW-LSB"),
            new('4', "FM",      "Set active VFO to FM"),
            new('B', "FM-N",    "Set active VFO to FM Narrow"),
            new('C', "DATA-U",  "Set active VFO to DATA-USB"),
            new('8', "DATA-L",  "Set active VFO to DATA-LSB"),
            new('6', "RTTY-L",  "Set active VFO to RTTY-LSB"),
            new('9', "RTTY-U",  "Set active VFO to RTTY-USB"),
            new('A', "DATA-FM", "Set active VFO to DATA-FM"),
            new('E', "PSK",     "Set active VFO to PSK")
        };

        public static bool TryParseFrequencyInput(string? raw, out long freqHz)
        {
            freqHz = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string cleaned = raw.Trim().ToLowerInvariant().Replace(",", ".").Replace(" ", "");
            bool forceMhz = false;
            bool forceKhz = false;
            bool forceHz = false;

            if (cleaned.EndsWith("mhz")) { forceMhz = true; cleaned = cleaned[..^3]; }
            else if (cleaned.EndsWith("khz")) { forceKhz = true; cleaned = cleaned[..^3]; }
            else if (cleaned.EndsWith("hz")) { forceHz = true; cleaned = cleaned[..^2]; }
            else if (cleaned.EndsWith("m")) { forceMhz = true; cleaned = cleaned[..^1]; }
            else if (cleaned.EndsWith("k")) { forceKhz = true; cleaned = cleaned[..^1]; }

            // Handle FT-710 dotted notation such as "7.355.000" or "14.074.500"
            string[] dotParts = cleaned.Split('.');
            if (dotParts.Length == 3 &&
                long.TryParse(dotParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long mhzPart) &&
                long.TryParse(dotParts[1].PadRight(3, '0')[..3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long khzPart) &&
                long.TryParse(dotParts[2].PadRight(3, '0')[..3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long hzPart))
            {
                long candidate = mhzPart * 1_000_000 + khzPart * 1_000 + hzPart;
                if (candidate >= MinFreqHz && candidate <= MaxFreqHz)
                {
                    freqHz = candidate;
                    return true;
                }
                return false;
            }

            if (!double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0)
                return false;

            double hzVal;
            if (forceHz)
                hzVal = value;
            else if (forceMhz)
                hzVal = value * 1_000_000.0;
            else if (forceKhz)
                hzVal = value * 1_000.0;
            else if (value <= 75.0)
                hzVal = value * 1_000_000.0; // e.g. 7.355 or 14.074 -> MHz
            else if (value <= 75_000.0)
                hzVal = value * 1_000.0;     // e.g. 9420 or 5900.5 -> kHz
            else
                hzVal = value;               // raw Hz

            long rounded = (long)Math.Round(hzVal);
            if (rounded < MinFreqHz || rounded > MaxFreqHz)
                return false;

            freqHz = rounded;
            return true;
        }

        public static string FormatFt710Frequency(long freqHz)
        {
            long mhz = freqHz / 1_000_000;
            long khz = (freqHz % 1_000_000) / 1_000;
            long hz = freqHz % 1_000;
            return $"{mhz}.{khz:D3}.{hz:D3}";
        }

        public static string DecodeYaesuMode(char code) => code switch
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
            _ => "MODE"
        };

        public static char? EncodeYaesuMode(string? modeName) => (modeName ?? "").Trim().ToUpperInvariant() switch
        {
            "LSB" => '1',
            "USB" => '2',
            "CW-U" => '3',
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

        public static string FormatAttLabel(int level) => level switch
        {
            1 => "6dB",
            2 => "12dB",
            3 => "18dB",
            _ => "OFF"
        };

        public static string FormatIpoLabel(int level) => level switch
        {
            1 => "AMP1",
            2 => "AMP2",
            _ => "IPO"
        };

        public static string FormatAgcLabel(int mode) => mode switch
        {
            0 => "OFF",
            1 => "FAST",
            2 => "MID",
            3 => "SLOW",
            _ => "AUTO"
        };

        public static string FormatStepLabel(long stepHz) => stepHz switch
        {
            >= 1_000_000 => $"{stepHz / 1_000_000} MHz",
            >= 1_000 => $"{stepHz / 1_000} kHz",
            _ => $"{stepHz} Hz"
        };

        public static (double NeedleAngleDeg, string Label, bool IsOverS9) ComputeSMeter(int rawValue)
        {
            int clamped = Math.Clamp(rawValue, 0, 255);
            double angle = -36.0 + (clamped / 255.0) * 72.0;

            if (clamped <= 130)
            {
                int sUnit = (int)Math.Round((clamped / 130.0) * 9.0);
                return (angle, $"S{sUnit}", false);
            }
            else
            {
                int overDb = (int)Math.Round(((clamped - 130.0) / 125.0) * 60.0);
                return (angle, $"S9+{overDb}", true);
            }
        }

        public static bool TryGetActiveBandRange(long activeHz, string activeBandBank, out double minKhz, out double maxKhz, out string bandLabel)
        {
            var primary = string.Equals(activeBandBank, "HAM", StringComparison.OrdinalIgnoreCase) ? HamBands : SwlBands;
            var secondary = string.Equals(activeBandBank, "HAM", StringComparison.OrdinalIgnoreCase) ? SwlBands : HamBands;

            foreach (var list in new[] { primary, secondary })
            {
                foreach (var band in list)
                {
                    if (band.MaxHz > band.MinHz && activeHz >= band.MinHz && activeHz <= band.MaxHz)
                    {
                        minKhz = band.MinHz / 1000.0;
                        maxKhz = band.MaxHz / 1000.0;
                        bandLabel = band.Label;
                        return true;
                    }
                }
            }

            minKhz = 0;
            maxKhz = 0;
            bandLabel = "";
            return false;
        }
    }
}
