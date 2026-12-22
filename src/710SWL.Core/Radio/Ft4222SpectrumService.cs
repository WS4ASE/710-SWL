using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace FT710Monitor.Core.Radio
{
    /// <summary>
    /// Cross-platform reader for live 850-point FFT spectrum frames from the Yaesu FT-710's
    /// internal FTDI FT4222H USB-to-SPI bridge ("FT4222 A").
    /// Supports Windows (LibFT4222-64.dll + ftd2xx.dll), macOS (libft4222.dylib + libftd2xx.dylib),
    /// and Linux (libft4222.so), and degrades gracefully to schedule-only mode if absent.
    /// </summary>
    public sealed class Ft4222SpectrumService : IDisposable
    {
        public const int FrameSize = 4096;
        public const int SpectrumBins = 850;

        private const uint FT_OK = 0;
        private const uint FT_OPEN_BY_DESCRIPTION = 2;

        // LibFT4222 enums
        private const int SYS_CLK_24 = 1;
        private const int SPI_IO_SINGLE = 1;
        private const int CLK_DIV_64 = 6;
        private const int CLK_IDLE_HIGH = 1;
        private const int CLK_LEADING = 0;
        private const byte SSO_MAP = 0x01;

        private readonly object _stateLock = new();
        private CancellationTokenSource? _cts;
        private Thread? _workerThread;
        private bool _disposed;

        private NativeApi? _api;

        public bool IsRunning { get; private set; }
        public bool IsStreaming { get; private set; }
        public string StatusText { get; private set; } = "FT4222 idle";

        public event Action<byte[]>? FrameReceived;
        public event Action<bool, string>? StatusChanged;

        public void Start()
        {
            lock (_stateLock)
            {
                if (_disposed || IsRunning) return;

                if (_api == null && !TryLoadNativeApi(out _api, out string loadErr))
                {
                    SetStatus(false, loadErr);
                    return;
                }

                _cts = new CancellationTokenSource();
                IsRunning = true;
                SetStatus(false, "Connecting FT4222 SPI...");

                _workerThread = new Thread(() => ReaderLoop(_cts.Token))
                {
                    IsBackground = true,
                    Name = "FT4222-Spectrum-Reader",
                    Priority = ThreadPriority.BelowNormal
                };
                _workerThread.Start();
            }
        }

        public void Stop()
        {
            Thread? threadToJoin;
            lock (_stateLock)
            {
                if (!IsRunning) return;
                IsRunning = false;
                _cts?.Cancel();
                threadToJoin = _workerThread;
                _workerThread = null;
            }

            if (threadToJoin != null && threadToJoin.IsAlive)
            {
                threadToJoin.Join(800);
            }

            lock (_stateLock)
            {
                _cts?.Dispose();
                _cts = null;
            }

            SetStatus(false, "FT4222 stopped");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }

        private void SetStatus(bool streaming, string text)
        {
            bool changed = IsStreaming != streaming || !string.Equals(StatusText, text, StringComparison.Ordinal);
            IsStreaming = streaming;
            StatusText = text;
            if (changed)
            {
                StatusChanged?.Invoke(streaming, text);
            }
        }

        private void ReaderLoop(CancellationToken ct)
        {
            var api = _api;
            if (api == null) return;

            byte[] rawFrame = new byte[FrameSize];
            byte[] spectrumA = new byte[SpectrumBins];
            byte[] spectrumB = new byte[SpectrumBins];
            bool useBufferA = true;

            while (!ct.IsCancellationRequested)
            {
                IntPtr handle = IntPtr.Zero;
                try
                {
                    if (!TryOpenAndInitDevice(api, out handle, out string openErr))
                    {
                        SetStatus(false, openErr);
                        if (ct.WaitHandle.WaitOne(2000)) break;
                        continue;
                    }

                    int consecutiveBadFrames = 0;
                    int zeroFrames = 0;
                    bool announcedLive = false;

                    while (!ct.IsCancellationRequested)
                    {
                        uint status = api.SpiSingleRead(handle, rawFrame, FrameSize, out ushort bytesRead, true);
                        if (status != FT_OK || bytesRead != FrameSize)
                        {
                            consecutiveBadFrames++;
                            if (consecutiveBadFrames >= 5)
                            {
                                SetStatus(false, "FT4222 SPI read interrupted — reconnecting...");
                                break;
                            }
                            if (ct.WaitHandle.WaitOne(40)) break;
                            continue;
                        }

                        // Validate 4-byte sync tail: 0xFF 0x01 0xEE 0x01
                        bool validSync = rawFrame[4092] == 0xFF &&
                                         rawFrame[4093] == 0x01 &&
                                         rawFrame[4094] == 0xEE &&
                                         rawFrame[4095] == 0x01;

                        if (!validSync)
                        {
                            bool allZero = true;
                            for (int i = 0; i < 64; i++)
                            {
                                if (rawFrame[i] != 0)
                                {
                                    allZero = false;
                                    break;
                                }
                            }

                            if (allZero)
                            {
                                zeroFrames++;
                                if (zeroFrames >= 10)
                                {
                                    SetStatus(false, "FT4222 waiting for scope data (enable SCU-LAN10 in FT-710 menu)");
                                }
                            }
                            else
                            {
                                consecutiveBadFrames++;
                                if (consecutiveBadFrames >= 12)
                                {
                                    SetStatus(false, "FT4222 re-syncing SPI stream...");
                                    break;
                                }
                            }

                            if (ct.WaitHandle.WaitOne(50)) break;
                            continue;
                        }

                        consecutiveBadFrames = 0;
                        zeroFrames = 0;

                        if (!announcedLive)
                        {
                            announcedLive = true;
                            SetStatus(true, "LIVE SPI (FT4222)");
                        }

                        byte[] target = useBufferA ? spectrumA : spectrumB;
                        useBufferA = !useBufferA;
                        for (int i = 0; i < SpectrumBins; i++)
                        {
                            target[i] = (byte)(~rawFrame[i] & 0xFF);
                        }

                        FrameReceived?.Invoke(target);

                        if (ct.WaitHandle.WaitOne(33)) break;
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    SetStatus(false, $"FT4222 error: {ex.Message}");
                }
                finally
                {
                    CloseDevice(api, handle);
                }

                if (!ct.IsCancellationRequested)
                {
                    if (ct.WaitHandle.WaitOne(350)) break;
                }
            }
        }

        private static bool TryOpenAndInitDevice(NativeApi api, out IntPtr handle, out string error)
        {
            handle = IntPtr.Zero;
            byte[] descBytes = Encoding.ASCII.GetBytes("FT4222 A\0");
            uint st = api.FtOpenEx(descBytes, FT_OPEN_BY_DESCRIPTION, out handle);
            if (st != FT_OK || handle == IntPtr.Zero)
            {
                error = "FT4222 A not found (USB / FTDI D2XX driver)";
                return false;
            }

            api.FtSetTimeouts(handle, 500, 500);

            st = api.SetClock(handle, SYS_CLK_24);
            if (st != FT_OK)
            {
                CloseDevice(api, handle);
                handle = IntPtr.Zero;
                error = $"FT4222_SetClock failed ({st})";
                return false;
            }

            st = api.SpiMasterInit(handle, SPI_IO_SINGLE, CLK_DIV_64, CLK_IDLE_HIGH, CLK_LEADING, SSO_MAP);
            if (st != FT_OK)
            {
                CloseDevice(api, handle);
                handle = IntPtr.Zero;
                error = $"FT4222_SPIMaster_Init failed ({st})";
                return false;
            }

            error = "";
            return true;
        }

        private static void CloseDevice(NativeApi api, IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            try { api.UnInitialize(handle); } catch { }
            try { api.FtClose(handle); } catch { }
        }

        private static bool TryLoadNativeApi(out NativeApi? api, out string error)
        {
            api = null;
            IntPtr d2xxHandle = IntPtr.Zero;
            IntPtr ft4222Handle = IntPtr.Zero;

            if (OperatingSystem.IsWindows())
            {
                d2xxHandle = TryLoadAny("ftd2xx.dll");
                if (d2xxHandle == IntPtr.Zero)
                {
                    error = "Schedule mode (ftd2xx.dll not installed)";
                    return false;
                }
                ft4222Handle = TryLoadAny("LibFT4222-64.dll", "LibFT4222.dll");
                if (ft4222Handle == IntPtr.Zero)
                {
                    error = "Schedule mode (LibFT4222-64.dll not found)";
                    return false;
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                d2xxHandle = TryLoadAny("libftd2xx.dylib", "/usr/local/lib/libftd2xx.dylib", "/opt/homebrew/lib/libftd2xx.dylib");
                ft4222Handle = TryLoadAny("libft4222.dylib", "/usr/local/lib/libft4222.dylib", "/opt/homebrew/lib/libft4222.dylib");
                if (ft4222Handle == IntPtr.Zero)
                {
                    error = "Schedule mode (libft4222.dylib not installed)";
                    return false;
                }
                if (d2xxHandle == IntPtr.Zero) d2xxHandle = ft4222Handle;
            }
            else if (OperatingSystem.IsLinux())
            {
                ft4222Handle = TryLoadAny(
                    "libft4222.so",
                    "/usr/local/lib/libft4222.so",
                    "libft4222.so.1.4.4.232",
                    "/usr/local/lib/libft4222.so.1.4.4.232",
                    "libft4222.so.1.4.4.44",
                    "/usr/local/lib/libft4222.so.1.4.4.44");
                if (ft4222Handle == IntPtr.Zero)
                {
                    error = "Schedule mode (libft4222.so not installed)";
                    return false;
                }
                // On Linux libft4222.so typically statically links D2XX; fall back to libftd2xx.so if needed
                d2xxHandle = NativeLibrary.TryGetExport(ft4222Handle, "FT_OpenEx", out _)
                    ? ft4222Handle
                    : TryLoadAny("libftd2xx.so", "/usr/local/lib/libftd2xx.so");
                if (d2xxHandle == IntPtr.Zero)
                {
                    error = "Schedule mode (libftd2xx.so not installed)";
                    return false;
                }
            }
            else
            {
                error = "Schedule mode (unsupported OS for FT4222)";
                return false;
            }

            try
            {
                var openEx = GetExport<FtOpenExDelegate>(d2xxHandle, "FT_OpenEx");
                var close = GetExport<FtCloseDelegate>(d2xxHandle, "FT_Close");
                var setTimeouts = GetExport<FtSetTimeoutsDelegate>(d2xxHandle, "FT_SetTimeouts");

                var setClock = GetExport<Ft4222SetClockDelegate>(ft4222Handle, "FT4222_SetClock");
                var spiInit = GetExport<Ft4222SpiMasterInitDelegate>(ft4222Handle, "FT4222_SPIMaster_Init");
                var spiRead = GetExport<Ft4222SpiMasterSingleReadDelegate>(ft4222Handle, "FT4222_SPIMaster_SingleRead");
                var unInit = GetExport<Ft4222UnInitializeDelegate>(ft4222Handle, "FT4222_UnInitialize");

                api = new NativeApi(openEx, close, setTimeouts, setClock, spiInit, spiRead, unInit);
                error = "";
                return true;
            }
            catch (Exception ex)
            {
                error = $"FT4222 symbol error: {ex.Message}";
                return false;
            }
        }

        private static IntPtr TryLoadAny(params string[] names)
        {
            string baseDir = AppContext.BaseDirectory;
            foreach (string name in names)
            {
                if (Path.IsPathRooted(name))
                {
                    if (NativeLibrary.TryLoad(name, out IntPtr absHandle))
                        return absHandle;
                    continue;
                }

                string[] candidates =
                {
                    Path.Combine(baseDir, name),
                    Path.Combine(baseDir, "libs", name),
                    name
                };
                foreach (string candidate in candidates)
                {
                    if (NativeLibrary.TryLoad(candidate, out IntPtr handle))
                        return handle;
                }
            }

            return IntPtr.Zero;
        }

        private static T GetExport<T>(IntPtr module, string exportName) where T : Delegate
        {
            if (!NativeLibrary.TryGetExport(module, exportName, out IntPtr addr))
                throw new EntryPointNotFoundException($"Missing export '{exportName}'.");
            return Marshal.GetDelegateForFunctionPointer<T>(addr);
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint FtOpenExDelegate(byte[] pvArg1, uint dwFlags, out IntPtr ftHandle);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint FtCloseDelegate(IntPtr ftHandle);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint FtSetTimeoutsDelegate(IntPtr ftHandle, uint dwReadTimeout, uint dwWriteTimeout);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint Ft4222SetClockDelegate(IntPtr ftHandle, int clk);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint Ft4222SpiMasterInitDelegate(
            IntPtr ftHandle, int ioLine, int clock, int cpol, int cpha, byte ssoMap);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint Ft4222SpiMasterSingleReadDelegate(
            IntPtr ftHandle, [Out] byte[] buffer, ushort bufferSize, out ushort sizeOfRead,
            [MarshalAs(UnmanagedType.Bool)] bool isEndTransaction);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint Ft4222UnInitializeDelegate(IntPtr ftHandle);

        private sealed record NativeApi(
            FtOpenExDelegate FtOpenEx,
            FtCloseDelegate FtClose,
            FtSetTimeoutsDelegate FtSetTimeouts,
            Ft4222SetClockDelegate SetClock,
            Ft4222SpiMasterInitDelegate SpiMasterInit,
            Ft4222SpiMasterSingleReadDelegate SpiSingleRead,
            Ft4222UnInitializeDelegate UnInitialize);
    }
}
