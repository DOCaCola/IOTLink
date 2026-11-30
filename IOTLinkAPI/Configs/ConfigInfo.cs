using IOTLinkAPI.Platform;
using IOTLinkAPI.Platform.Events;
using System.Collections.Generic;
using System.IO;
using static IOTLinkAPI.Configs.ConfigurationManager;

namespace IOTLinkAPI.Configs
{
    public class ConfigInfo
    {
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();

        public Configuration Config { get; private set; }

        /// <summary>
        /// Full paths of the files pulled in with !include.
        /// </summary>
        public IReadOnlyCollection<string> IncludedFiles { get; private set; }

        public ConfigType ConfigType { get; set; }

        public event ConfigReloadedHandler OnConfigReloadHandler;

        public void Raise_OnConfigReloadHandler(object sender, ConfigReloadEventArgs e)
        {
            OnConfigReloadHandler?.Invoke(sender, e);
        }

        public ConfigInfo(object config, IReadOnlyCollection<string> includedFiles)
        {
            SetConfig(config, includedFiles);
        }

        public void SetConfig(object config, IReadOnlyCollection<string> includedFiles)
        {
            Config = Configuration.BuildConfiguration(null, config);
            IncludedFiles = includedFiles;
        }

        internal bool IsWatching => _watchers.Count > 0;

        /// <summary>
        /// Watch the configuration file and every included file, replacing previous watchers.
        /// </summary>
        internal void Watch(string path, FileSystemEventHandler onChanged)
        {
            foreach (FileSystemWatcher watcher in _watchers)
                watcher.Dispose();
            _watchers.Clear();

            var files = new List<string> { path };
            files.AddRange(IncludedFiles);
            foreach (string file in files)
            {
                var watcher = new FileSystemWatcher(Path.GetDirectoryName(file), Path.GetFileName(file));
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime;
                watcher.Changed += onChanged;
                watcher.Created += onChanged;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
        }

        internal void SetWatching(bool enabled)
        {
            foreach (FileSystemWatcher watcher in _watchers)
                watcher.EnableRaisingEvents = enabled;
        }
    }
}
