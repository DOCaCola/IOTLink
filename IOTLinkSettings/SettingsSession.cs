using IOTLinkAPI.Helpers;
using IOTLinkSettings.Schema;
using IOTLinkSettings.Yaml;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace IOTLinkSettings
{
    /// <summary>
    /// An installed add-on: its manifest and, when it has one, its configuration file.
    /// </summary>
    internal sealed class AddonEntry
    {
        public string Directory { get; init; }
        public SettingsFile Manifest { get; init; }
        public SettingsFile Config { get; init; }

        public string Id => Manifest.Document?.GetValue(new[] { "id" }) ?? System.IO.Path.GetFileName(Directory);
        public string Name => Manifest.Document?.GetValue(new[] { "name" }) ?? Id;
    }

    /// <summary>
    /// All settings files of the local IOT Link installation.
    /// </summary>
    internal sealed class SettingsSession
    {
        internal const string EngineSchemaFile = "configuration.schema.json";
        internal const string AddonSchemaFile = "config.schema.json";

        private readonly Dictionary<string, SettingsFile> _includes = new Dictionary<string, SettingsFile>(StringComparer.OrdinalIgnoreCase);

        public SettingsFile Engine { get; }

        public IReadOnlyList<AddonEntry> Addons { get; }

        public event EventHandler FilesChanged;

        private SettingsSession(SettingsFile engine, IReadOnlyList<AddonEntry> addons)
        {
            Engine = engine;
            Addons = addons;
            foreach (SettingsFile file in Files)
                file.Changed += OnFileChanged;
        }

        public static SettingsSession Load()
        {
            string enginePath = Path.Combine(PathHelper.ConfigPath(), "configuration.yaml");
            if (!File.Exists(enginePath))
                throw new FileNotFoundException($"IOT Link is not installed on this computer. The configuration file {enginePath} is missing.", enginePath);

            var engine = new SettingsFile(enginePath, SchemaNode.Load(Path.Combine(PathHelper.BaseAppPath(), EngineSchemaFile)));
            var addons = new List<AddonEntry>();
            foreach (string directory in Directory.GetDirectories(PathHelper.AddonsPath()).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                string manifest = Path.Combine(directory, "addon.yaml");
                if (!File.Exists(manifest))
                    continue;

                string config = Path.Combine(directory, "config.yaml");
                string schema = Path.Combine(directory, AddonSchemaFile);
                addons.Add(new AddonEntry
                {
                    Directory = directory,
                    Manifest = new SettingsFile(manifest, null, alwaysRequiresRestart: true),
                    Config = File.Exists(config) ? new SettingsFile(config, File.Exists(schema) ? SchemaNode.Load(schema) : null) : null
                });
            }

            return new SettingsSession(engine, addons);
        }

        /// <summary>
        /// Every loaded file, including opened !include files.
        /// </summary>
        public IEnumerable<SettingsFile> Files =>
            new[] { Engine }
                .Concat(Addons.SelectMany(addon => new[] { addon.Manifest, addon.Config }))
                .Where(file => file != null)
                .Concat(_includes.Values)
                .ToList();

        /// <summary>
        /// Open a file referenced with !include from the owner file.
        /// </summary>
        public SettingsFile OpenInclude(SettingsFile owner, string fileName, SchemaNode schema)
        {
            string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(owner.Path), fileName));
            if (!_includes.TryGetValue(path, out SettingsFile file))
            {
                file = new SettingsFile(path, schema);
                file.Changed += OnFileChanged;
                _includes.Add(path, file);
            }
            return file;
        }

        /// <summary>
        /// Validate a file and the files it includes against their schemas.
        /// </summary>
        public List<string> Validate(SettingsFile file)
        {
            if (file.ParseError != null)
                return new List<string> { file.ParseError };
            if (file.Schema == null)
                return new List<string>();

            Func<string, SchemaNode, YamlTextDocument> openInclude = (fileName, schema) =>
            {
                SettingsFile include = OpenInclude(file, fileName, schema);
                return include.ParseError == null ? include.Document : throw new InvalidDataException($"{fileName}: {include.ParseError}");
            };
            try
            {
                return SchemaValidator.Validate(file.Schema, file.Document, openInclude, reportUnknownKeys: false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                return new List<string> { ex.Message };
            }
        }

        private void OnFileChanged(object sender, EventArgs e)
        {
            FilesChanged?.Invoke(sender, e);
        }
    }
}
