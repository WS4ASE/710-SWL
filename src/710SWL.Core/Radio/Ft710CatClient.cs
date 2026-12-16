using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Swl710.Core.Models;

namespace Swl710.Core.Radio
{
    public sealed class Ft710CatClient : IDisposable
    {
        private SerialPort? _serialPort;
        private DateTime _suppressPollUntilUtc = DateTime.MinValue;
        private int _pollCounter = 0;

        public RadioStateSnapshot State { get; } = new();
        public bool IsConnected => _serialPort != null && _serialPort.IsOpen;
        public string? ConnectedPortName => _serialPort?.PortName;
        public int ConnectedBaudRate => _serialPort?.BaudRate ?? 38400;

        /// <summary>
        /// Enumerates serial ports across Windows, Linux, and macOS, prioritizing USB-serial
        /// adapters (CP210x / FT-710 Enhanced COM Port) ahead of noisy legacy system TTYs.
        /// </summary>
        public static List<string> GetAvailablePorts()
        {
            var rawPorts = new List<string>();
            try
            {
                rawPorts.AddRange(SerialPort.GetPortNames());
            }
            catch
            {
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                // On macOS, /dev/cu.* is the callout device (preferred over /dev/tty.*)
                try
                {
                    foreach (string dev in Directory.EnumerateFiles("/dev", "cu.*"))
                    {
                        if (!rawPorts.Contains(dev, StringComparer.Ordinal))
                            rawPorts.Add(dev);
                    }
                }
                catch { }

                return rawPorts
                    .Where(p => p.StartsWith("/dev/cu.", StringComparison.Ordinal))
                    .Where(p => !p.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.Ordinal)
                    .OrderByDescending(p => p.Contains("SLAB", StringComparison.OrdinalIgnoreCase) || p.Contains("usbserial", StringComparison.OrdinalIgnoreCase))
                    .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                // On Linux, FT-710 CP210x exposes /dev/ttyUSB0 & /dev/ttyUSB1 (and sometimes /dev/ttyACM*)
                var preferred = rawPorts
                    .Where(p => p.Contains("ttyUSB", StringComparison.OrdinalIgnoreCase) ||
                                p.Contains("ttyACM", StringComparison.OrdinalIgnoreCase) ||
                                p.Contains("rfcomm", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                // Append serial-by-id symlinks or fallback ttyS* only if no USB ports exist
                if (preferred.Count > 0)
                    return preferred;

                return rawPorts
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            // Windows: natural sort COM1, COM2, COM10...
            return rawPorts
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p =>
                {
                    if (p.StartsWith("COM", StringComparison.OrdinalIgnoreCase) &&
                        int.TryParse(p.AsSpan(3), out int num))
                        return num;
                    return int.MaxValue;
                })
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static string FormatConnectErrorHint(Exception ex, string portName)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) &&
                (ex is UnauthorizedAccessException || ex.Message.Contains("denied", StringComparison.OrdinalIgnoreCase)))
            {
                return $"Permission denied opening {portName}. Add your user to the dialout group (sudo usermod -aG dialout $USER) and log back in.";
            }
            return $"Serial Error: {ex.Message}";
        }

        public void Connect(string portName, int baudRate)
        {
            Disconnect();
            var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
            {
                ReadTimeout = 250,
                WriteTimeout = 250,
                NewLine = ";",
                DtrEnable = false,
                RtsEnable = true
            };
            try
            {
                port.Open();
                _serialPort = port;
                _pollCounter = 0;
            }
            catch
            {
                port.Dispose();
                throw;
            }
        }

        public void Disconnect()
        {
            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen) _serialPort.Close();
                }
                catch { }
                try { _serialPort.Dispose(); } catch { }
                _serialPort = null;
            }
            State.SMeterRaw = 0;
        }

        public bool PollOnce()
        {
            if (_serialPort == null || !_serialPort.IsOpen) return false;
            if (DateTime.UtcNow < _suppressPollUntilUtc) return false;

            _serialPort.DiscardInBuffer();
            _serialPort.Write("VS;FA;MD0;FB;MD1;SM0;");

            for (int i = 0; i < 6; i++)
            {
                if (_serialPort.BytesToRead == 0)
                    Thread.Sleep(12);

                string resp = _serialPort.ReadTo(";");
                if (resp.StartsWith("VS", StringComparison.Ordinal) && resp.Length >= 3)
                {
                    State.IsVfoBActive = resp[2] == '1';
                }
                else if (resp.StartsWith("FA", StringComparison.Ordinal) && long.TryParse(resp.AsSpan(2), out long freqA))
                {
                    State.FreqAHz = freqA;
                }
                else if (resp.StartsWith("MD0", StringComparison.Ordinal) && resp.Length >= 4)
                {
                    State.ModeA = Ft710Protocol.DecodeYaesuMode(resp[3]);
                }
                else if (resp.StartsWith("FB", StringComparison.Ordinal) && long.TryParse(resp.AsSpan(2), out long freqB))
                {
                    State.FreqBHz = freqB;
                }
                else if (resp.StartsWith("MD1", StringComparison.Ordinal) && resp.Length >= 4)
                {
                    State.ModeB = Ft710Protocol.DecodeYaesuMode(resp[3]);
                }
                else if (resp.StartsWith("SM0", StringComparison.Ordinal) && int.TryParse(resp.AsSpan(3), out int smVal))
                {
                    State.SMeterRaw = Math.Clamp(smVal, 0, 255);
                }
            }

            _pollCounter++;
            if (_pollCounter == 1 || _pollCounter % 4 == 0)
            {
                ReadRxControls();
            }

            return true;
        }

        private void ReadRxControls()
        {
            if (_serialPort == null || !_serialPort.IsOpen) return;

            try
            {
                _serialPort.DiscardInBuffer();
                _serialPort.Write("RA0;PA0;NB0;NR0;GT0;");

                for (int i = 0; i < 5; i++)
                {
                    if (_serialPort.BytesToRead == 0)
                        Thread.Sleep(10);

                    string resp = _serialPort.ReadTo(";");
                    if (resp.StartsWith("RA0", StringComparison.Ordinal) && resp.Length >= 4 && int.TryParse(resp.AsSpan(3, 1), out int att))
                        State.RxAttLevel = Math.Clamp(att, 0, 3);
                    else if (resp.StartsWith("PA0", StringComparison.Ordinal) && resp.Length >= 4 && int.TryParse(resp.AsSpan(3, 1), out int ipo))
                        State.RxIpoLevel = Math.Clamp(ipo, 0, 2);
                    else if (resp.StartsWith("NB0", StringComparison.Ordinal) && resp.Length >= 4)
                        State.RxNbOn = resp[3] == '1';
                    else if (resp.StartsWith("NR0", StringComparison.Ordinal) && resp.Length >= 4)
                        State.RxNrOn = resp[3] == '1';
                    else if (resp.StartsWith("GT0", StringComparison.Ordinal) && resp.Length >= 4 && int.TryParse(resp.AsSpan(3, 1), out int agc))
                        State.RxAgcMode = Math.Clamp(agc, 0, 4);
                }
            }
            catch
            {
            }
        }

        public void WriteCommand(string command, int suppressPollMs = 350)
        {
            if (_serialPort == null || !_serialPort.IsOpen) return;
            _suppressPollUntilUtc = DateTime.UtcNow.AddMilliseconds(suppressPollMs);
            _serialPort.DiscardInBuffer();
            _serialPort.Write(command);
        }

        public string TuneActiveVfo(long freqHz, string? modeName, string sourceDescription)
        {
            freqHz = Math.Clamp(freqHz, Ft710Protocol.MinFreqHz, Ft710Protocol.MaxFreqHz);
            string vfoLabel = State.IsVfoBActive ? "VFO-B" : "VFO-A";
            char? modeCode = string.IsNullOrWhiteSpace(modeName) ? null : Ft710Protocol.EncodeYaesuMode(modeName);

            if (State.IsVfoBActive)
            {
                State.FreqBHz = freqHz;
                if (!string.IsNullOrWhiteSpace(modeName)) State.ModeB = modeName;
            }
            else
            {
                State.FreqAHz = freqHz;
                if (!string.IsNullOrWhiteSpace(modeName)) State.ModeA = modeName;
            }

            string modeSuffix = string.IsNullOrWhiteSpace(modeName) ? "" : $" {modeName}";
            if (IsConnected)
            {
                string freqCmd = State.IsVfoBActive ? $"FB{freqHz:D9};" : $"FA{freqHz:D9};";
                string modeCmd = modeCode.HasValue
                    ? (State.IsVfoBActive ? $"MD1{modeCode.Value};" : $"MD0{modeCode.Value};")
                    : "";
                WriteCommand(freqCmd + modeCmd);
                return $"Tuned {vfoLabel} to {Ft710Protocol.FormatFt710Frequency(freqHz)} MHz{modeSuffix} ({sourceDescription}).";
            }

            return $"Preview {vfoLabel}: {Ft710Protocol.FormatFt710Frequency(freqHz)} MHz{modeSuffix} ({sourceDescription}) — connect CAT to tune FT-710.";
        }

        public string SwapVfo()
        {
            State.IsVfoBActive = !State.IsVfoBActive;
            if (IsConnected)
            {
                WriteCommand("SV;");
                return $"Swapped VFO — {(State.IsVfoBActive ? "VFO-B" : "VFO-A")} is now active.";
            }
            return $"Preview: {(State.IsVfoBActive ? "VFO-B" : "VFO-A")} active (connect CAT to swap on FT-710).";
        }

        public string SelectBand(BandDefinition band)
        {
            if (band.Bank == "HAM" && !string.IsNullOrEmpty(band.HamBandCode))
            {
                if (IsConnected)
                {
                    WriteCommand($"BS{band.HamBandCode};", suppressPollMs: 450);
                    return $"FT-710 switched to {band.Label} band (CAT: BS{band.HamBandCode};).";
                }
                return TuneActiveVfo(band.DefaultFreqHz, band.DefaultMode, $"{band.Label} band");
            }

            return TuneActiveVfo(band.DefaultFreqHz, band.DefaultMode, $"{band.Label} band");
        }

        public string SetActiveMode(ModeDefinition mode)
        {
            if (State.IsVfoBActive) State.ModeB = mode.Label;
            else State.ModeA = mode.Label;

            string vfoLabel = State.IsVfoBActive ? "VFO-B" : "VFO-A";
            if (IsConnected)
            {
                string cmd = State.IsVfoBActive ? $"MD1{mode.CatCode};" : $"MD0{mode.CatCode};";
                WriteCommand(cmd);
                return $"Set {vfoLabel} mode to {mode.Label} (CAT: {cmd}).";
            }
            return $"Preview {vfoLabel} mode: {mode.Label} — connect CAT to set on FT-710.";
        }

        public string CycleAtt()
        {
            State.RxAttLevel = (State.RxAttLevel + 1) % 4;
            return SendRx($"RA0{State.RxAttLevel};", $"RF Attenuator set to {Ft710Protocol.FormatAttLabel(State.RxAttLevel)}");
        }

        public string CycleIpo()
        {
            State.RxIpoLevel = (State.RxIpoLevel + 1) % 3;
            return SendRx($"PA0{State.RxIpoLevel};", $"Preamp / IPO set to {Ft710Protocol.FormatIpoLabel(State.RxIpoLevel)}");
        }

        public string ToggleNb()
        {
            State.RxNbOn = !State.RxNbOn;
            return SendRx($"NB0{(State.RxNbOn ? 1 : 0)};", $"Noise Blanker {(State.RxNbOn ? "ON" : "OFF")}");
        }

        public string ToggleNr()
        {
            State.RxNrOn = !State.RxNrOn;
            return SendRx($"NR0{(State.RxNrOn ? 1 : 0)};", $"Digital Noise Reduction {(State.RxNrOn ? "ON" : "OFF")}");
        }

        public string CycleAgc()
        {
            State.RxAgcMode = State.RxAgcMode switch
            {
                4 => 1,
                1 => 2,
                2 => 3,
                3 => 0,
                _ => 4
            };
            return SendRx($"GT0{State.RxAgcMode};", $"AGC set to {Ft710Protocol.FormatAgcLabel(State.RxAgcMode)}");
        }

        private string SendRx(string cmd, string action)
        {
            if (IsConnected)
            {
                WriteCommand(cmd);
                return $"FT-710: {action}.";
            }
            return $"Preview: {action} — connect CAT to control FT-710.";
        }

        public void Dispose() => Disconnect();
    }
}
