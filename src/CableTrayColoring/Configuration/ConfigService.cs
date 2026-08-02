using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CableTrayColoring.Configuration
{
    /// <summary>
    /// Load / save config.json. Urutan pencarian:
    ///   1. environment variable CT_COLORING_CONFIG (folder jaringan, satu standar se-tim)
    ///   2. %APPDATA%\CableTrayColoring\config.json
    ///   3. config.default.json di samping DLL, dicopy ke (2) saat pertama jalan
    /// </summary>
    public static class ConfigService
    {
        public const string EnvVariable = "CT_COLORING_CONFIG";

        private static ColoringConfig _cached;
        private static string _loadedFrom;
        private static string _lastError;

        private static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        /// <summary>Path file yang terakhir berhasil dibaca (kosong kalau pakai default bawaan).</summary>
        public static string LoadedFrom
        {
            get { return _loadedFrom ?? string.Empty; }
        }

        /// <summary>Pesan error terakhir saat load, kalau ada.</summary>
        public static string LastError
        {
            get { return _lastError ?? string.Empty; }
        }

        public static ColoringConfig Current
        {
            get
            {
                if (_cached == null) Reload();
                return _cached;
            }
        }

        public static ColoringConfig Reload()
        {
            _lastError = null;
            _loadedFrom = null;

            string path = ResolveConfigPath();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try
                {
                    ColoringConfig cfg = JsonSerializer.Deserialize<ColoringConfig>(File.ReadAllText(path), ReadOptions);
                    if (cfg != null)
                    {
                        Normalize(cfg);
                        _cached = cfg;
                        _loadedFrom = path;
                        return _cached;
                    }
                    _lastError = "File config kosong atau tidak valid: " + path;
                }
                catch (Exception ex)
                {
                    // Config rusak tidak boleh membuat add-in gagal load - pakai default,
                    // tapi simpan errornya supaya bisa ditampilkan ke user.
                    _lastError = "Gagal membaca " + path + Environment.NewLine + ex.Message;
                }
            }

            _cached = BuiltInDefault();
            Normalize(_cached);
            return _cached;
        }

        /// <summary>Path config yang aktif dipakai (untuk tombol Edit Config).</summary>
        public static string ResolveConfigPath()
        {
            string fromEnv = Environment.GetEnvironmentVariable(EnvVariable);
            if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim('"');

            string userPath = UserConfigPath;
            if (File.Exists(userPath)) return userPath;

            // Pertama kali jalan: seed dari config.default.json di samping DLL.
            try
            {
                string shipped = Path.Combine(AddinDirectory, "config.default.json");
                if (File.Exists(shipped))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(userPath));
                    File.Copy(shipped, userPath, false);
                    return userPath;
                }
            }
            catch (Exception ex)
            {
                _lastError = "Gagal menyalin config.default.json: " + ex.Message;
            }

            return userPath;
        }

        public static string UserConfigPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "CableTrayColoring",
                    "config.json");
            }
        }

        public static string AddinDirectory
        {
            get
            {
                try
                {
                    string loc = Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(loc)) return Path.GetDirectoryName(loc);
                }
                catch (Exception)
                {
                    // Assembly.Location bisa kosong pada beberapa skenario load; jatuh ke cwd.
                }
                return Directory.GetCurrentDirectory();
            }
        }

        public static void Save(ColoringConfig config, string path = null)
        {
            if (config == null) throw new ArgumentNullException("config");
            string target = string.IsNullOrWhiteSpace(path) ? ResolveConfigPath() : path;
            string dir = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(target, JsonSerializer.Serialize(config, WriteOptions));
            _cached = config;
            _loadedFrom = target;
        }

        /// <summary>Isi nilai kosong dengan default supaya sisa kode tidak perlu null-check.</summary>
        private static void Normalize(ColoringConfig cfg)
        {
            if (string.IsNullOrWhiteSpace(cfg.NamePattern)) cfg.NamePattern = "{prefix}_E_ServiceType_{service}_{cats}";
            if (string.IsNullOrWhiteSpace(cfg.DriverParameter)) cfg.DriverParameter = "Comments";
            if (string.IsNullOrWhiteSpace(cfg.DefaultOperator)) cfg.DefaultOperator = "equals";
            if (string.IsNullOrWhiteSpace(cfg.IfcOverrideParameter)) cfg.IfcOverrideParameter = "IfcSingleMaterialOverride";
            if (string.IsNullOrWhiteSpace(cfg.SharedParameterGroup)) cfg.SharedParameterGroup = "CT_Coloring";
            if (cfg.DefaultCategories == null || cfg.DefaultCategories.Count == 0)
                cfg.DefaultCategories = new System.Collections.Generic.List<string> { "CableTray", "CableTrayFitting" };
            if (cfg.Presets == null) cfg.Presets = new System.Collections.Generic.List<PresetSpec>();
            if (cfg.AutoRules == null) cfg.AutoRules = new System.Collections.Generic.List<AutoRuleSpec>();
            if (cfg.Fallback == null) cfg.Fallback = new FallbackSpec();
            if (cfg.Navisworks == null) cfg.Navisworks = new NavisworksSpec();

            foreach (PresetSpec p in cfg.Presets)
            {
                if (string.IsNullOrWhiteSpace(p.LinePattern)) p.LinePattern = "Solid";
                // Nama berisi spasi saja akan membuat filter tanpa nama; anggap kosong.
                p.FilterName = string.IsNullOrWhiteSpace(p.FilterName) ? null : p.FilterName.Trim();
                if (p.Categories != null && p.Categories.Count == 0) p.Categories = null;
                if (cfg.UpperCaseMaterialNames && !string.IsNullOrWhiteSpace(p.Material))
                    p.Material = p.Material.ToUpperInvariant();
            }

            if (cfg.UpperCaseMaterialNames && !string.IsNullOrWhiteSpace(cfg.Fallback.Material))
                cfg.Fallback.Material = cfg.Fallback.Material.ToUpperInvariant();
        }

        /// <summary>
        /// Dipakai kalau config.json tidak bisa dibaca. Isinya sengaja sama dengan
        /// config.default.json supaya add-in yang jatuh ke fallback tidak tiba-tiba
        /// kehilangan setengah standarnya.
        /// </summary>
        private static ColoringConfig BuiltInDefault()
        {
            ColoringConfig cfg = new ColoringConfig();

            // --- containment: ikut DefaultCategories (tray + fitting) ---
            AddPreset(cfg, "LowVoltage", "LV LADDER", "CT_LV", 0, 0, 255, null);
            AddPreset(cfg, "HighVoltage", "HV LADDER", "CT_HV", 255, 0, 255, null);
            AddPreset(cfg, "Lighting", "LIGHTING TRAY", "CT_LIGHTING", 128, 0, 255, null);
            AddPreset(cfg, "ExtraLowVoltage", "ELV TRAY", "CT_ELV", 0, 160, 80, null);
            AddPreset(cfg, "FireAlarm", "FIRE TRAY", "CT_FIRE", 255, 0, 0, null);

            // --- fixture, equipment, device: kategori sendiri per preset ---
            AddPreset(cfg, "LightingFixture", "LIGHTING FIXTURE", "CT_LTG_FIXTURE", 255, 192, 0,
                new List<string> { "LightingFixture", "LightingDevice" });
            AddPreset(cfg, "ElectricalEquipment", "ELECTRICAL EQUIPMENT", "CT_ELEC_EQUIP", 0, 112, 192,
                new List<string> { "ElectricalEquipment", "ElectricalFixture" });
            AddPreset(cfg, "FireAlarmDevice", "FIRE ALARM DEVICE", "CT_FA_DEVICE", 255, 0, 0,
                new List<string> { "FireAlarmDevice" });
            AddPreset(cfg, "DataComms", "DATA COMMS DEVICE", "CT_DATA_DEVICE", 0, 176, 80,
                new List<string> { "DataDevice", "CommunicationDevice", "TelephoneDevice" });
            AddPreset(cfg, "SecurityDevice", "SECURITY DEVICE", "CT_SEC_DEVICE", 112, 48, 160,
                new List<string> { "SecurityDevice" });

            return cfg;
        }

        private static void AddPreset(
            ColoringConfig cfg, string service, string value, string material,
            int r, int g, int b, List<string> categories)
        {
            cfg.Presets.Add(new PresetSpec
            {
                Service = service,
                Value = value,
                Material = material,
                LineColor = new[] { r, g, b },
                SurfaceColor = new[] { r, g, b },
                Transparency = 0,
                Categories = categories
            });
        }
    }
}
