using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Swl710.Core.Models;
using Swl710.Core.Platform;

namespace Swl710.Core.Storage
{
    public static class AppDataStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public static AppSettings LoadSettings()
        {
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !File.Exists(AppPaths.SettingsPath))
                {
                    string legacySettings = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "FT710Monitor",
                        "settings.json");
                    if (File.Exists(legacySettings))
                    {
                        Directory.CreateDirectory(AppPaths.AppDataDir);
                        File.Copy(legacySettings, AppPaths.SettingsPath, overwrite: false);
                    }
                }

                if (!File.Exists(AppPaths.SettingsPath))
                    return new AppSettings();

                string json = File.ReadAllText(AppPaths.SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }

        public static void SaveSettings(AppSettings settings)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.AppDataDir);
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                File.WriteAllText(AppPaths.SettingsPath, json);
            }
            catch
            {
            }
        }

        public static List<FavoriteStation> LoadFavorites()
        {
            try
            {
                if (File.Exists(AppPaths.FavoritesPath))
                {
                    string json = File.ReadAllText(AppPaths.FavoritesPath);
                    var loaded = JsonSerializer.Deserialize<List<FavoriteStation>>(json);
                    if (loaded != null)
                        return loaded;
                }
            }
            catch
            {
            }

            var defaults = new List<FavoriteStation>
            {
                new() { FrequencyKhz = 5000.0,  Mode = "AM", Name = "WWV Standard Time & Freq", Notes = "Fort Collins, CO (USA)" },
                new() { FrequencyKhz = 10000.0, Mode = "AM", Name = "WWV Standard Time & Freq", Notes = "Fort Collins, CO (USA)" },
                new() { FrequencyKhz = 15000.0, Mode = "AM", Name = "WWV Standard Time & Freq", Notes = "Fort Collins, CO (USA)" },
                new() { FrequencyKhz = 7850.0,  Mode = "AM", Name = "CHU Canada Time Signal",   Notes = "Ottawa, ON (Canada)" }
            };
            SaveFavorites(defaults);
            return defaults;
        }

        public static void SaveFavorites(List<FavoriteStation> favorites)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.AppDataDir);
                string json = JsonSerializer.Serialize(favorites, JsonOptions);
                File.WriteAllText(AppPaths.FavoritesPath, json);
            }
            catch
            {
            }
        }
    }
}
