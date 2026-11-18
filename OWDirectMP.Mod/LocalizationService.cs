using System;
using System.Collections.Generic;

namespace OWDirectMP.Mod
{
    public static class LocalizationService
    {
        private static string _currentLanguage = "en";

        private static readonly Dictionary<string, Dictionary<string, string>> Translations = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["menu.connect"] = "Connect",
                ["menu.disconnect"] = "Disconnect",
                ["menu.status.connected"] = "Connected",
                ["menu.status.connecting"] = "Connecting...",
                ["menu.status.offline"] = "Offline",
                ["toast.friend_spawned"] = "Friend was revived inside the ship!",
                ["toast.waiting_observatory"] = "Waiting for all travelers to reach the Observatory before zooming out...",
                ["eye.galaxy_zoom"] = "All travelers assembled. Zooming out...",
                ["eye.jam_session"] = "The travelers begin their final song.",
                ["eye.instrument_gathered"] = "{0} joined the circle.",
                ["toast.connected"] = "Connected to server as {0}",
                ["toast.disconnected"] = "Disconnected from server",
                ["toast.joined"] = "{0} joined the expedition",
                ["toast.left"] = "{0} left the expedition",
                ["dlc.alarm_triggered"] = "An Alarm Totem detected a traveler in the Dream World!",
                ["dlc.vision_shared"] = "Vision shared with the Prisoner."
            },
            ["fa"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["menu.connect"] = "اتصال",
                ["menu.disconnect"] = "قطع اتصال",
                ["menu.status.connected"] = "متصل",
                ["menu.status.connecting"] = "در حال اتصال...",
                ["menu.status.offline"] = "آفلاین",
                ["toast.friend_spawned"] = "همسفر در سفینه احیا شد!",
                ["toast.waiting_observatory"] = "در انتظار رسیدن همه مسافران به رصدخانه قبل از زوم‌اوت...",
                ["eye.galaxy_zoom"] = "همه مسافران حاضرند. در حال زوم‌اوت...",
                ["eye.jam_session"] = "مسافران نواختن قطعه پایانی را آغاز کردند.",
                ["eye.instrument_gathered"] = "{0} به حلقه مسافران پیوست.",
                ["toast.connected"] = "به عنوان {0} به سرور متصل شدید",
                ["toast.disconnected"] = "اتصال با سرور قطع شد",
                ["toast.joined"] = "{0} به کاوش پیوست",
                ["toast.left"] = "{0} سفر را ترک کرد",
                ["dlc.alarm_triggered"] = "توتم هشدار یکی از مسافران را در دنیای رویا شناسایی کرد!",
                ["dlc.vision_shared"] = "رویا و خاطره با زندانی به اشتراک گذاشته شد."
            }
        };

        public static string CurrentLanguage
        {
            get => _currentLanguage;
            set
            {
                if (!string.IsNullOrEmpty(value) && Translations.ContainsKey(value))
                    _currentLanguage = value.ToLowerInvariant();
            }
        }

        public static string Get(string key, params object[] args)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;

            if (!Translations.TryGetValue(_currentLanguage, out var table) || !table.TryGetValue(key, out string val))
            {
                // Fallback to English
                if (Translations["en"].TryGetValue(key, out val))
                {
                    // found in English
                }
                else
                {
                    val = key;
                }
            }

            if (args != null && args.Length > 0)
            {
                try
                {
                    return string.Format(val, args);
                }
                catch
                {
                    return val;
                }
            }

            return val;
        }

        public static void RegisterTranslations(string langCode, Dictionary<string, string> customDictionary)
        {
            if (string.IsNullOrEmpty(langCode) || customDictionary == null) return;
            string code = langCode.ToLowerInvariant();
            if (!Translations.TryGetValue(code, out var table))
            {
                table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Translations[code] = table;
            }

            foreach (var kvp in customDictionary)
            {
                table[kvp.Key] = kvp.Value;
            }
        }
    }
}
