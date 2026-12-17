using System.Globalization;
using System.Text.RegularExpressions;

namespace FT710Monitor.Core.Models
{
    public class ScheduleEntry
    {
        public double FrequencyKhz { get; set; }
        public int StartMinutesUtc { get; set; }
        public int EndMinutesUtc { get; set; }
        public string TimeWindow { get; set; } = "";
        public string Days { get; set; } = "";
        public bool IsEibiFormat { get; set; } = false;
        public string StationName { get; set; } = "";
        public string Language { get; set; } = "";
        public string PowerKw { get; set; } = "";
        public string Azimuth { get; set; } = "";
        public double? TargetLat { get; set; }
        public double? TargetLon { get; set; }
        public string DistanceDisplay { get; set; } = "";
        public string BearingDisplay { get; set; } = "";
        public string TargetArea { get; set; } = "";
        public string TransmitterSite { get; set; } = "";
        public string CirafZones { get; set; } = "";
        public string Remarks { get; set; } = "";

        public string PowerDisplay => FormatPowerKw(PowerKw);

        public static string FormatPowerKw(string? raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s) || s == "-")
                return "";

            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double kw))
            {
                if (kw <= 0) return "";
                string num = kw.ToString("0.######", CultureInfo.InvariantCulture);
                if (num.StartsWith("0.", StringComparison.Ordinal))
                    num = num[1..];
                return $"{num} Kw";
            }

            return s;
        }

        public string LanguageDisplay
        {
            get
            {
                string l = (Language ?? "").Trim();
                if (string.IsNullOrEmpty(l) || l == "-")
                    return "";

                string upper = l.ToUpperInvariant();
                if (upper == "TIME" || upper == "TIME SIGNAL")
                    return "Time Signal";

                if (upper.StartsWith("DATA:"))
                {
                    string rest = l[5..].Trim();
                    string? detected = DetectDataType(rest);
                    if (detected != null) return detected;
                    if (!string.IsNullOrEmpty(rest) && !rest.Equals("DATA", StringComparison.OrdinalIgnoreCase))
                        return rest;
                    return DetectDataType($"{StationName} {Remarks}") ?? "Data";
                }

                if (upper == "DATA" || upper == "-D")
                    return DetectDataType($"{StationName} {Remarks}") ?? "Data";

                return l;
            }
        }

        private static string? DetectDataType(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string u = text.ToUpperInvariant();

            if (u.Contains("TIME SIGNAL") || u.Contains("TIME STN") || u.Contains("STANDARD TIME") ||
                Regex.IsMatch(u, @"\b(TIME|WWV|WWVH|WWVB|CHU|DCF77|JJY|BPM|RWM|RTZ|RBU|MSF|HBG|BPC|HLA|LOL)\b"))
                return "Time Signal";
            if (u.Contains("BEACON") || Regex.IsMatch(u, @"\b(BCN|NDB|DGPS)\b"))
                return "Beacon";
            if (u.Contains("WEFAX") || u.Contains("FAX"))
                return "Fax";
            if (u.Contains("NAVTEX"))
                return "Navtex";
            if (u.Contains("RADAR") || u.Contains("OTHR") || u.Contains("CODAR"))
                return "Radar";
            if (u.Contains("VOLMET"))
                return "Volmet";
            if (u.Contains("HFDL"))
                return "HFDL";
            if (u.Contains("STANAG"))
                return "STANAG";
            if (u.Contains("RTTY"))
                return "RTTY";
            if (u.Contains("ALE"))
                return "ALE";
            if (u.Contains("DRM"))
                return "DRM";
            if (u.Contains("SITOR"))
                return "Sitor";
            if (u.Contains("MORSE") || Regex.IsMatch(u, @"\bCW\b"))
                return "Morse";
            if (u.Contains("TELEX"))
                return "Telex";
            if (u.Contains("EMAIL"))
                return "Email";
            if (u.Contains("PULSE"))
                return "Pulse";
            if (u.Contains("JAMMING") || Regex.IsMatch(u, @"\bJAM\b"))
                return "Jamming";
            if (u.Contains("NUMBERS"))
                return "Numbers";
            if (u.Contains("MARKER"))
                return "Marker";
            if (u.Contains("VOICE"))
            {
                var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string? spoken = tokens.FirstOrDefault(t =>
                    !t.Equals("DATA", StringComparison.OrdinalIgnoreCase) &&
                    !t.Equals("VOICE", StringComparison.OrdinalIgnoreCase) &&
                    !t.Equals("SELCALL", StringComparison.OrdinalIgnoreCase) &&
                    !t.Equals("SELCAL", StringComparison.OrdinalIgnoreCase));
                return spoken != null ? $"Voice ({spoken})" : "Voice";
            }

            return null;
        }

        public string TargetDisplay => FormatTargetArea(TargetArea);

        public static string FormatTargetArea(string? raw)
        {
            string code = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(code)) return "";

            if (code.Contains('/'))
            {
                var parts = code.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length > 1)
                {
                    var formatted = new List<string>(parts.Length);
                    foreach (string part in parts)
                    {
                        string? dirOnly = FormatDirectionWord(part);
                        formatted.Add(dirOnly ?? FormatSingleTargetCode(part));
                    }
                    return string.Join(" / ", formatted);
                }
            }

            return FormatSingleTargetCode(code);
        }

        private static string FormatSingleTargetCode(string code)
        {
            if (code.StartsWith('(') && code.EndsWith(')'))
            {
                string inner = code[1..^1].Trim();
                if (!string.IsNullOrEmpty(inner))
                {
                    string countryPart = inner;
                    string? subDir = null;
                    if (inner.Length > 1 && char.IsLower(inner[^1]))
                    {
                        int splitAt = inner.Length - 1;
                        while (splitAt > 0 && char.IsLower(inner[splitAt - 1]))
                            splitAt--;
                        countryPart = inner[..splitAt].Trim();
                        subDir = FormatDirectionWord(inner[splitAt..]);
                    }

                    string? resolved = TryResolveCountryName(countryPart);
                    if (resolved != null)
                        return subDir != null ? $"{resolved} ({subDir})" : resolved;
                }
            }

            string? exact = code.ToUpperInvariant() switch
            {
                "AF" => "Africa",
                "AM" => "Americas",
                "AS" => "Asia",
                "AT" => "Atlantic",
                "AU" or "AUS" => "Australia",
                "CA" or "CAM" => "Central America",
                "CAR" => "Caribbean",
                "CAU" => "Caucasus",
                "CIS" => "Former USSR (CIS)",
                "CNA" => "Central N. America",
                "ENA" => "Eastern N. America",
                "WNA" => "Western N. America",
                "NA" or "NAM" => "North America",
                "SA" or "SAM" => "South America",
                "LA" or "LAM" => "Latin America",
                "EU" => "Europe",
                "WEU" => "Western Europe",
                "EEU" => "Eastern Europe",
                "NEU" => "Northern Europe",
                "SEU" => "Southern Europe",
                "CEU" => "Central Europe",
                "SEE" => "Southeast Europe",
                "FE" => "Far East",
                "GLO" or "WORLD" or "ALL" => "Global",
                "IN" => "Indian Subcontinent",
                "IO" => "Indian Ocean",
                "ME" => "Middle East",
                "OC" => "Oceania",
                "PA" or "PAC" => "Pacific",
                "SEA" => "Southeast Asia",
                "SIB" => "Siberia",
                "TIB" => "Tibet",
                "EAF" => "East Africa",
                "WAF" => "West Africa",
                "NAF" => "North Africa",
                "SAF" => "South Africa",
                "CAF" => "Central Africa",
                "EAS" => "East Asia",
                "SAS" => "South Asia",
                "CAS" => "Central Asia",
                "WAS" => "West Asia",
                "NAO" => "N. Atlantic Ocean",
                "SAO" => "S. Atlantic Ocean",
                "WIO" => "W. Indian Ocean",
                "NE" => "Northeast",
                "NW" => "Northwest",
                "SE" => "Southeast",
                "SW" => "Southwest",
                "NNE" => "North-Northeast",
                "NNW" => "North-Northwest",
                "SSE" => "South-Southeast",
                "SSW" => "South-Southwest",
                "ENE" => "East-Northeast",
                "ESE" => "East-Southeast",
                "WNW" => "West-Northwest",
                "WSW" => "West-Southwest",
                "N" => "North",
                "S" => "South",
                "E" => "East",
                "W" => "West",
                _ => null
            };
            if (exact != null) return exact;

            var m = Regex.Match(
                code,
                @"^(n|s|e|w|c|ne|nw|se|sw)?(NA|CA|SA|LA|EU|AF|ME|AS|AU|PA|AT|IO|OC|FE)(n|s|e|w|c|ne|nw|se|sw)?$");
            if (m.Success)
            {
                string prefixDir = FormatDirectionAdjective(m.Groups[1].Value);
                string region = m.Groups[2].Value switch
                {
                    "NA" => "North America",
                    "CA" => "Central America",
                    "SA" => "South America",
                    "LA" => "Latin America",
                    "EU" => "Europe",
                    "AF" => "Africa",
                    "ME" => "Middle East",
                    "AS" => "Asia",
                    "AU" => "Australia",
                    "PA" => "Pacific",
                    "AT" => "Atlantic",
                    "IO" => "Indian Ocean",
                    "OC" => "Oceania",
                    "FE" => "Far East",
                    _ => m.Groups[2].Value
                };

                if (!string.IsNullOrEmpty(prefixDir))
                    return $"{prefixDir} {region}";

                string suffixDir = FormatDirectionAdjective(m.Groups[3].Value);
                return !string.IsNullOrEmpty(suffixDir) ? $"{suffixDir} {region}" : region;
            }

            return TryResolveCountryName(code) ?? code;
        }

        private static string? FormatDirectionWord(string dir) => dir switch
        {
            "n" => "North",
            "s" => "South",
            "e" => "East",
            "w" => "West",
            "c" => "Central",
            "ne" => "Northeast",
            "nw" => "Northwest",
            "se" => "Southeast",
            "sw" => "Southwest",
            _ => null
        };

        private static string FormatDirectionAdjective(string dir) => dir switch
        {
            "n" => "Northern",
            "s" => "Southern",
            "e" => "Eastern",
            "w" => "Western",
            "c" => "Central",
            "ne" => "Northeast",
            "nw" => "Northwest",
            "se" => "Southeast",
            "sw" => "Southwest",
            _ => ""
        };

        public string? GoogleMapsUrl
        {
            get
            {
                if (TargetLat.HasValue && TargetLon.HasValue)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "https://www.google.com/maps/search/?api=1&query={0:F5},{1:F5}",
                        TargetLat.Value,
                        TargetLon.Value);
                }

                string query = ResolveLocationQuery(TransmitterSite);
                if (string.IsNullOrWhiteSpace(query))
                    return null;

                return $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(query)}";
            }
        }

        public string LocationTooltip => (TargetLat.HasValue && TargetLon.HasValue)
            ? $"Open transmitter coordinates ({TargetLat.Value:F4}, {TargetLon.Value:F4}) in Google Maps"
            : (string.IsNullOrWhiteSpace(TransmitterSite) ? "" : $"Search \"{ResolveLocationQuery(TransmitterSite)}\" in Google Maps");

        private static string ResolveLocationQuery(string? raw)
        {
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return "";

            string trimmed = s.TrimStart('/');
            string prefix = trimmed.Split(new[] { '-', ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? trimmed;

            return TryResolveCountryName(prefix) ?? s;
        }

        public static string? TryResolveCountryName(string code)
        {
            return code.ToUpperInvariant() switch
            {
                "G" or "UK" or "GBR" => "United Kingdom",
                "USA" or "US" => "United States",
                "CAN" => "Canada",
                "D" or "DEU" => "Germany",
                "F" or "FRA" => "France",
                "I" or "ITA" => "Italy",
                "E" or "ESP" => "Spain",
                "POR" or "PRT" => "Portugal",
                "HOL" or "NLD" => "Netherlands",
                "BEL" => "Belgium",
                "SUI" or "CHE" => "Switzerland",
                "AUT" => "Austria",
                "NOR" => "Norway",
                "S" or "SWE" => "Sweden",
                "FIN" => "Finland",
                "DNK" => "Denmark",
                "ISL" => "Iceland",
                "FRO" => "Faroe Islands",
                "GRL" => "Greenland",
                "IRL" => "Ireland",
                "POL" => "Poland",
                "CZE" => "Czechia",
                "SVK" => "Slovakia",
                "HNG" or "HUN" => "Hungary",
                "ROU" => "Romania",
                "BUL" or "BGR" => "Bulgaria",
                "HRV" => "Croatia",
                "BIH" => "Bosnia and Herzegovina",
                "SRB" => "Serbia",
                "MNE" => "Montenegro",
                "MKD" => "North Macedonia",
                "SVN" => "Slovenia",
                "EST" => "Estonia",
                "LTU" => "Lithuania",
                "BLR" => "Belarus",
                "MDA" => "Moldova",
                "GRC" => "Greece",
                "CYP" => "Cyprus",
                "MLT" => "Malta",
                "GIB" => "Gibraltar",
                "TUR" => "Turkey",
                "RUS" => "Russia",
                "UKR" => "Ukraine",
                "GEO" => "Georgia",
                "AZE" => "Azerbaijan",
                "KGZ" => "Kyrgyzstan",
                "TJK" => "Tajikistan",
                "AFG" => "Afghanistan",
                "CHN" => "China",
                "TWN" => "Taiwan",
                "MNG" => "Mongolia",
                "J" or "JPN" => "Japan",
                "KOR" => "South Korea",
                "KRE" => "North Korea",
                "IND" => "India",
                "PAK" => "Pakistan",
                "BGD" => "Bangladesh",
                "NPL" => "Nepal",
                "MMR" or "BRM" => "Myanmar",
                "THA" => "Thailand",
                "LAO" => "Laos",
                "CBG" => "Cambodia",
                "VTN" => "Vietnam",
                "INS" or "IDN" => "Indonesia",
                "PHL" => "Philippines",
                "AUS" => "Australia",
                "NZL" => "New Zealand",
                "VUT" => "Vanuatu",
                "SLM" => "Solomon Islands",
                "B" or "BRA" => "Brazil",
                "ARG" => "Argentina",
                "MEX" => "Mexico",
                "CUB" => "Cuba",
                "CLM" or "COL" => "Colombia",
                "PRU" or "PER" => "Peru",
                "BOL" => "Bolivia",
                "EQA" => "Ecuador",
                "CHL" => "Chile",
                "EGY" => "Egypt",
                "AFS" or "ZAF" => "South Africa",
                "NIG" or "NGA" => "Nigeria",
                "BEN" => "Benin",
                "AGL" => "Angola",
                "MOZ" => "Mozambique",
                "TZA" => "Tanzania",
                "SOM" => "Somalia",
                "SSD" => "South Sudan",
                "ERI" => "Eritrea",
                "DJI" => "Djibouti",
                "MLI" => "Mali",
                "LBR" => "Liberia",
                "LSO" => "Lesotho",
                "MAU" => "Mauritius",
                "ROD" => "Rodrigues",
                "ETH" => "Ethiopia",
                "KEN" => "Kenya",
                "MAR" or "MRC" => "Morocco",
                "ALG" or "DZA" => "Algeria",
                "TUN" => "Tunisia",
                "AOE" => "Western Sahara",
                "ARS" or "SAU" => "Saudi Arabia",
                "IRN" => "Iran",
                "IRQ" => "Iraq",
                "JOR" => "Jordan",
                "ISR" => "Israel",
                "UAE" or "ARE" => "United Arab Emirates",
                "OMA" or "OMN" => "Oman",
                "KWT" => "Kuwait",
                "QAT" => "Qatar",
                "BHR" => "Bahrain",
                "VAT" => "Vatican City",
                "MCO" => "Monaco",
                "ASC" => "Ascension Island",
                "AZR" => "Azores",
                "CNR" => "Canary Islands",
                "MDR" => "Madeira",
                "GUM" => "Guam",
                "MRA" => "Saipan Northern Mariana Islands",
                "PLW" => "Palau",
                "MDG" => "Madagascar",
                "STP" => "Sao Tome and Principe",
                "BOT" or "BWA" => "Botswana",
                "PO" => "Polar",
                _ => null
            };
        }
    }
}
