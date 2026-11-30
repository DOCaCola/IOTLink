using IOTLinkAPI.Common.Yaml;
using IOTLinkAPI.Helpers;
using IOTLinkAPI.Platform;
using IOTLinkAPI.Platform.Events;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using YamlDotNet.Serialization;

namespace IOTLinkAPI.Configs
{
    public class ConfigurationManager
    {
        private static ConfigurationManager _instance;

        private static Dictionary<string, ConfigInfo> _configs = new Dictionary<string, ConfigInfo>();

        public delegate void ConfigReloadedHandler(object sender, ConfigReloadEventArgs e);

        /// <summary>
        /// Get object instance
        /// </summary>
        /// <returns></returns>
        public static ConfigurationManager GetInstance()
        {
            if (_instance == null)
                _instance = new ConfigurationManager();

            return _instance;
        }

        /// <summary>
        /// ConfigurationManager constructor
        /// </summary>
        private ConfigurationManager()
        {

        }

        /// <summary>
        /// Retrieve the configuration from out internal cache or load it if necessary.
        /// </summary>
        /// <param name="path">String containing the configuration file path</param>
        /// <returns>Configuration</returns>
        public Configuration GetConfiguration(string path)
        {
            ConfigInfo configInfo = GetConfiguration(path, false);
            if (configInfo == null)
                return null;

            return configInfo.Config;
        }

        /// <summary>
        /// Set the handler for handling the reload configuration event.
        /// </summary>
        /// <param name="path">String containing the configuration file path</param>
        /// <param name="configReloadedHandler">ConfigReloadedHandler delegate</param>
        public void SetReloadHandler(string path, ConfigReloadedHandler configReloadedHandler)
        {
            SetReloadHandler(path, configReloadedHandler, ConfigType.CONFIGURATION_ADDON);
        }

        public void RemoveReloadHandler(string path, ConfigReloadedHandler configReloadedHandler)
        {
            if (_configs.TryGetValue(Path.GetFullPath(path), out var configInfo))
                configInfo.OnConfigReloadHandler -= configReloadedHandler;
        }

        /// <summary>
        /// Set the handler for handling the reload configuration event.
        /// </summary>
        /// <param name="path">String containing the configuration file path</param>
        /// <param name="configReloadedHandler">ConfigReloadedHandler delegate</param>
        /// <param name="configType">Configuration Type</param>
        internal void SetReloadHandler(string path, ConfigReloadedHandler configReloadedHandler, ConfigType configType)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                LoggerHelper.Warn("Trying to set a reload handler for empty path.");
                return;
            }

            path = Path.GetFullPath(path);
            if (!_configs.ContainsKey(path))
            {
                LoggerHelper.Warn("Trying to set a reload handler for a key which doesn't exists: {0}", path);
                return;
            }

            ConfigInfo configInfo = _configs[path];
            configInfo.ConfigType = configType;
            configInfo.OnConfigReloadHandler += configReloadedHandler;

            LoggerHelper.Verbose("Setting up file system watcher: {0}", path);
            lock (configInfo)
            {
                if (!configInfo.IsWatching)
                {
                    LoggerHelper.Debug("Creating new watchers for {0}", path);
                    WatchConfiguration(path, configInfo);
                }
            }
        }

        /// <summary>
        /// Reload the configuration when the file itself or one of its included files changes.
        /// </summary>
        private static void WatchConfiguration(string path, ConfigInfo configInfo)
        {
            configInfo.Watch(path, (sender, e) => OnConfigChanged(path, sender));
        }

        /// <summary>
        /// Retrieve the configuration from out internal cache or load it if necessary.
        /// </summary>
        /// <param name="path">String containing the configuration file path</param>
        /// <param name="reload">If set to true, it will reload the configuration file</param>
        /// <returns>Configuration</returns>
        private static ConfigInfo GetConfiguration(string path, bool reload = false)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            path = Path.GetFullPath(path);
            if (reload == false && _configs.ContainsKey(path) && _configs[path].Config != null)
                return _configs[path];

            object config = LoadConfigurationFromFile(path, out IReadOnlyCollection<string> includedFiles);
            if (config == null)
            {
                LoggerHelper.Error("Configuration file not found: {0}", path);
                return null;
            }

            if (!_configs.ContainsKey(path))
                _configs.Add(path, new ConfigInfo(config, includedFiles));
            else
                _configs[path].SetConfig(config, includedFiles);

            return _configs[path];
        }

        /// <summary>
        /// Load the configuration object from its file.
        /// </summary>
        /// <param name="path">String containing the configuration file path</param>
        /// <param name="includedFiles">Full paths of the files pulled in with !include</param>
        /// <returns></returns>
        private static object LoadConfigurationFromFile(string path, out IReadOnlyCollection<string> includedFiles)
        {
            includedFiles = Array.Empty<string>();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            path = Path.GetFullPath(path);
            string configText = PathHelper.GetFileText(path);
            if (string.IsNullOrWhiteSpace(configText))
                return null;

            try
            {
                using (StringReader reader = new StringReader(configText))
                {
                    var builder = new DeserializerBuilder();
                    var includeOptions = new YamlIncludeNodeDeserializerOptions
                    {
                        DirectoryName = Path.GetDirectoryName(path),
                        Deserializer = builder.Build()
                    };
                    var includeNodeDeserializer = new YamlIncludeNodeDeserializer(includeOptions);

                    var deserializer = new DeserializerBuilder()
                        .WithTagMapping(YamlIncludeNodeDeserializer.TAG, typeof(IncludeRef))
                        .WithNodeDeserializer(includeNodeDeserializer, s => s.OnTop())
                        .Build();

                    object config = deserializer.Deserialize<object>(reader);
                    includedFiles = includeOptions.IncludedFiles.ToArray();
                    return config;
                }
            }
            catch (Exception ex)
            {
                LoggerHelper.Error("Error while reading configuration file: {0}", ex);
            }

            return null;
        }

        /// <summary>
        /// Handle configuration file changes.
        /// </summary>
        /// <param name="path">Full path of the configuration file that owns the changed file</param>
        /// <param name="sender"></param>
        private static void OnConfigChanged(string path, object sender)
        {
            var watched = _configs[path];
            lock (watched)
            {
                // Coalesce writes while the editor finishes saving. Watch again before reading
                // so an edit during parsing or a long-running reload handler is queued.
                watched.SetWatching(false);
                try
                {
                    Thread.Sleep(3000);
                }
                finally
                {
                    watched.SetWatching(true);
                }

                IReadOnlyCollection<string> previousIncludes = watched.IncludedFiles;
                ConfigInfo configInfo = GetConfiguration(path, true);
                if (configInfo == null)
                {
                    LoggerHelper.Info("Configuration file {0} cannot be reloaded.", path);
                    return;
                }

                if (!configInfo.IncludedFiles.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(previousIncludes))
                    WatchConfiguration(path, configInfo);

                LoggerHelper.Debug("Firing events for reloaded configuration file {0}", path);
                configInfo.Raise_OnConfigReloadHandler(sender, new ConfigReloadEventArgs
                {
                    FilePath = path,
                    ConfigType = configInfo.ConfigType
                });
            }
        }
    }
}
