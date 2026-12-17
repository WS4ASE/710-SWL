using Avalonia;
using FT710Monitor.Core.Platform;

namespace FT710Monitor.Desktop
{
    internal sealed class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            }
            catch (Exception ex)
            {
                try
                {
                    var plat = new DefaultPlatformServices();
                    Directory.CreateDirectory(plat.ConfigDirectory);
                    File.WriteAllText(
                        Path.Combine(plat.ConfigDirectory, "crash.log"),
                        $"{DateTime.UtcNow:O}\n{ex}\n");
                }
                catch { }
                Console.Error.WriteLine(ex);
                throw;
            }
        }

        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
    }
}
