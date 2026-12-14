// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using LibreLancer.Exceptions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using Nexus.Assets;
using LibreLancer.Data.Ini;

namespace LibreLancer
{
    [ParsedSection]
    [Serializable]
	public partial class GameConfig
	{
        public GameSettings Settings = new();

        [Entry("freelancer_path")]
		public string FreelancerPath = "";
        [Entry("res_width")]
		public int BufferWidth = 1024;
        [Entry("res_height")]
		public int BufferHeight = 768;
        [Entry("uuid")]
		public Guid UUID = Guid.Empty;
        [Entry("text_language")]
        public string TextLanguage = "";

        [Entry("cluster_gateway_url")]
        public string ClusterGatewayUrl = "";
        [Entry("cluster_target_system")]
        public string ClusterTargetSystem = "li01";
        [Entry("cluster_region")]
        public string ClusterRegion = "eu";
        [Entry("chat_enabled_channels")]
        public string ChatEnabledChannels = "World|Region|Guild|Alliance|Party|Whisper";
        [Entry("chat_channel_colors")]
        public string ChatChannelColors = "World=FFFFFFFF|Region=6495EDFF|Guild=90EE90FF|Alliance=FFD700FF|Party=9370DBFF|Whisper=FFB6C1FF";
        [Entry("chat_mention_highlight_color")]
        public string ChatMentionHighlightColor = "FFD54AFF";

        internal HashSet<string> ExplicitSettings { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void MarkRendererOptionExplicit(string name) => ExplicitSettings.Add(name);

        [XmlIgnore]
		public Func<FreelancerGame, GameState>? CustomState;

        public event Action<GameConfig>? Saved;
        private Func<string> filePath;

		private GameConfig(Func<string> filePath)
		{
			this.filePath = filePath;
		}

		public GameConfig()
		{
            filePath = DefaultConfigPath;
		}

		public static bool CheckFLDirectory(string dir)
        {
            Data.IO.FileSystem fs;
            try
            {
                fs = Data.IO.FileSystem.FromPath(dir, true);
            }
            catch
            {
                return false;
            }
            return fs.FileExists("librelancer.ini") || fs.FileExists("EXE\\freelancer.ini");
        }

        public Data.IO.FileSystem CreateFreelancerFileSystem()
        {
            try
            {
                var fs = Data.IO.FileSystem.FromPath(FreelancerPath);
                if (fs.FileExists("librelancer.ini") || fs.FileExists("EXE\\freelancer.ini"))
                {
                    var overlayDirectory = Path.Combine(AppContext.BaseDirectory, "lib", "data");
                    if (Directory.Exists(overlayDirectory))
                        fs.FileProviders.Add(new Data.IO.FreelancerDataOverlayFileProvider(overlayDirectory));
                    var packageProvider = NexusPackageFileProvider.LoadActive(AppContext.BaseDirectory,
                        SDLIOStream.OpenRead);
                    if (packageProvider is not null)
                        fs.FileProviders.Add(packageProvider);
                    return fs;
                }
            }
            catch (DirectoryNotFoundException)
            {
                // Report the same actionable configuration error as for an invalid install root.
            }
            catch (FileNotFoundException)
            {
                // The configured archive may have been removed after configuration was saved.
            }

            throw new InvalidFreelancerDirectory(FreelancerPath);
        }

        internal void ApplyFreelancerRendererOptions(Data.IO.FileSystem vfs)
        {
            const string path = @"EXE\Freelancer.ini";
            if (!vfs.FileExists(path))
            {
                FLLog.Info("Config", $"No {path} found for renderer defaults.");
                return;
            }

            var sectionFound = false;
            foreach (var section in IniFile.ParseFile(path, vfs))
            {
                if (section.Name.Equals("LancerNexusRender", StringComparison.OrdinalIgnoreCase))
                {
                    sectionFound = true;
                    Settings.ApplyFreelancerRendererOptions(section, ExplicitSettings);
                    FLLog.Info("Config", $"Read {section.Count} renderer defaults from {vfs.GetBackingFileName(path) ?? path}; explicit local and startup settings take precedence.");
                }
            }
            if (!sectionFound)
                FLLog.Info("Config", $"No [LancerNexusRender] section found in {path}.");
        }

        public void Validate()
        {
            _ = CreateFreelancerFileSystem();
        }

		public static GameConfig Create(bool loadFile = true, Func<string>? filePath = null)
		{
            if (!loadFile)
            {
                return new GameConfig((filePath ?? DefaultConfigPath));
            }

			var cfgpath = (filePath ?? DefaultConfigPath)();
            if (SDLIOStream.FileExists(cfgpath))
            {
                var allS = IniFile.ParseFile(cfgpath, null, false, null).ToArray();
                var lS = allS.FirstOrDefault(x => x.Name == "Librelancer");
                var set = allS.FirstOrDefault(x => x.Name == "Settings");

                GameConfig? cfg;
                if (lS != null)
                {
                    TryParse(lS, out cfg);
                    cfg!.filePath = (filePath ?? DefaultConfigPath);
                }
                else
                {
                    cfg = new((filePath ?? DefaultConfigPath));
                }
                if (set != null)
                {
                    GameSettings.TryParse(set, out var settings);
                    cfg.Settings = settings ?? new();
                    foreach (var entry in set)
                        cfg.ExplicitSettings.Add(entry.Name);
                }

                if (cfg.UUID == Guid.Empty)
                {
                    cfg.UUID = Guid.NewGuid();
                }

                return cfg;
            }
            else
            {
                var cfg = new GameConfig((filePath ?? DefaultConfigPath));
                if (cfg.UUID == Guid.Empty)
                {
                    cfg.UUID = Guid.NewGuid();
                }

                cfg.Save();
                return cfg;
            }
		}

		public void Save()
        {
            Saved?.Invoke(this);

            // A save must never destroy values it was not given. When the in-memory
            // value is empty (config re-created after a failed read, settings applied
            // from a screen that does not carry cluster fields), keep what the file
            // already had instead of writing an empty line.
            var previous = ReadExistingValues();
            string Keep(string key, string current) =>
                !string.IsNullOrWhiteSpace(current)
                    ? current
                    : previous.TryGetValue(key, out var existing) ? existing : current;

            var target = filePath();
            var temp = target + ".tmp";
            using (var writer = new StreamWriter(temp))
            {
                writer.WriteLine("[Librelancer]");
                writer.WriteLine($"freelancer_path = {Keep("freelancer_path", FreelancerPath)}");
                writer.WriteLine($"res_width = {BufferWidth}");
                writer.WriteLine($"res_height = {BufferHeight}");
                writer.WriteLine($"uuid = {UUID:D}");
                writer.WriteLine($"text_language = {Keep("text_language", TextLanguage)}");
                writer.WriteLine($"cluster_gateway_url = {Keep("cluster_gateway_url", ClusterGatewayUrl)}");
                writer.WriteLine($"cluster_target_system = {Keep("cluster_target_system", ClusterTargetSystem)}");
                writer.WriteLine($"cluster_region = {Keep("cluster_region", ClusterRegion)}");
                writer.WriteLine($"chat_enabled_channels = {ChatEnabledChannels}");
                writer.WriteLine($"chat_channel_colors = {ChatChannelColors}");
                writer.WriteLine($"chat_mention_highlight_color = {ChatMentionHighlightColor}");
                writer.WriteLine();
                Settings.Write(writer);
            }

            File.Move(temp, target, true);
        }

        private Dictionary<string, string> ReadExistingValues()
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string path;
            try
            {
                path = filePath();
            }
            catch
            {
                return values;
            }

            if (!File.Exists(path))
            {
                return values;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch
            {
                return values;
            }

            foreach (var line in lines)
            {
                var separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var key = line[..separator].Trim();
                var value = line[(separator + 1)..].Trim();
                if (key.Length != 0 && value.Length != 0)
                {
                    values[key] = value;
                }
            }

            return values;
        }

        private static string DefaultConfigPath()
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "librelancer.ini");
		}
	}
}
