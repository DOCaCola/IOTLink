using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using IOTLinkAPI.Configs;
using IOTLinkSettings;
using IOTLinkSettings.Schema;
using IOTLinkSettings.Yaml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MQTTnet.Client.Options;
using YamlDotNet.Serialization;

namespace IOTLinkService.Tests
{
    [TestClass]
    public class SettingsTests
    {
        private static readonly string RepositoryRoot = FindRepositoryRoot();

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(directory.FullName, "IOTLink.sln")))
                directory = directory.Parent;
            return directory.FullName;
        }

        private static string RepositoryFile(params string[] parts) => Path.Combine(parts.Prepend(RepositoryRoot).ToArray());

        [TestMethod]
        public void SettingAValueRewritesOnlyThatValue()
        {
            string original = File.ReadAllText(RepositoryFile("Assets", "config.yaml-sample"));
            var document = new YamlTextDocument(original);

            document.SetValue(new[] { "mqtt", "tcp", "hostname" }, "broker.local");
            document.SetValue(new[] { "mqtt", "lwt", "connectMsg" }, "online");
            document.SetValue(new[] { "logging", "level" }, "6");

            string expected = original
                .Replace("    hostname: \r\n", "    hostname: broker.local\r\n")
                .Replace("    connectMsg: \"ON\"\r\n", "    connectMsg: \"online\"\r\n")
                .Replace("  level: 4\r\n", "  level: 6\r\n");
            Assert.AreEqual(expected, document.Text);
            Assert.AreEqual("broker.local", document.GetValue(new[] { "mqtt", "tcp", "hostname" }));
        }

        [TestMethod]
        public void SettingAMissingValueCreatesItsGroupsBelowTheParent()
        {
            var document = new YamlTextDocument("a:\n  b: 1\n# end\n");

            document.SetValue(new[] { "a", "c", "d" }, "x");
            document.SetValue(new[] { "e" }, "y");

            Assert.AreEqual("a:\n  b: 1\n  c:\n    d: x\ne: y\n# end\n", document.Text);
        }

        [TestMethod]
        public void AnIncludeIsAddedBelowAGroupThatHoldsOnlyComments()
        {
            var document = new YamlTextDocument("monitors:\n  #Chrome: !include apps/Chrome.yaml\nother: 1\n");

            document.SetInclude(new[] { "monitors", "Chrome" }, "apps/Chrome.yaml");

            Assert.AreEqual("monitors:\n  Chrome: !include apps/Chrome.yaml\n  #Chrome: !include apps/Chrome.yaml\nother: 1\n", document.Text);
            Assert.AreEqual("apps/Chrome.yaml", document.GetInclude(new[] { "monitors", "Chrome" }));
            Assert.IsNull(document.GetValue(new[] { "monitors", "Chrome" }));
        }

        [TestMethod]
        public void RemovingAGroupRemovesItsNestedLines()
        {
            var document = new YamlTextDocument("monitors:\n  A:\n    x: 1\n    list:\n      - a\n  B:\n    x: 2\n");

            document.Remove(new[] { "monitors", "A" });

            Assert.AreEqual("monitors:\n  B:\n    x: 2\n", document.Text);
        }

        [TestMethod]
        public void ListsAreWrittenAsBlockSequencesAndClearedWhenEmpty()
        {
            var document = new YamlTextDocument("processes:\nwindows:\n");

            document.SetSequence(new[] { "processes" }, new[] { "chrome", "my app: beta" });
            Assert.AreEqual("processes:\n  - chrome\n  - \"my app: beta\"\nwindows:\n", document.Text);
            CollectionAssert.AreEqual(new[] { "chrome", "my app: beta" }, document.GetSequence(new[] { "processes" }).ToList());

            document.SetSequence(new[] { "processes" }, Array.Empty<string>());
            Assert.AreEqual("processes:\nwindows:\n", document.Text);
        }

        [DataTestMethod]
        [DataRow("#hash")]
        [DataRow("a: b")]
        [DataRow("null")]
        [DataRow(" padded ")]
        [DataRow("quote \" and \\ backslash")]
        public void ValuesThatNeedQuotesReadBackUnchanged(string value)
        {
            var document = new YamlTextDocument("key: old\n");

            document.SetValue(new[] { "key" }, value);

            Assert.AreEqual(value, document.GetValue(new[] { "key" }));
        }

        [TestMethod]
        public void InlineCollectionsAreLeftToTheYamlEditor()
        {
            var document = new YamlTextDocument("group: { a: 1 }\n");

            Assert.ThrowsException<InvalidOperationException>(() => document.SetValue(new[] { "group", "a" }, "2"));
            Assert.AreEqual("group: { a: 1 }\n", document.Text);
        }

        [TestMethod]
        public void InvalidYamlIsKeptAsAnUnsavedEditUntilFixed()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".yaml");
            byte[] original = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("a: 1\n")).ToArray();
            File.WriteAllBytes(path, original);
            try
            {
                var file = new SettingsFile(path, null);

                file.SetText("a: [1\n");
                Assert.IsNotNull(file.ParseError);
                Assert.AreEqual("a: [1\n", file.Text);
                Assert.AreEqual("1", file.Document.GetValue(new[] { "a" }));
                Assert.IsTrue(file.IsDirty);

                file.SetText("a: 2\n");
                Assert.IsNull(file.ParseError);
                file.Save();

                CollectionAssert.AreEqual(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("a: 2\n")).ToArray(), File.ReadAllBytes(path));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(path + ".bak"));
                Assert.IsFalse(file.IsDirty);
            }
            finally
            {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
        }

        [TestMethod]
        public void ShippedConfigurationsMatchTheirSchemas()
        {
            string processMonitor = RepositoryFile("Addons", "ProcessMonitor");
            var files = new[]
            {
                (Schema: RepositoryFile("Assets", "configuration.schema.json"), Config: RepositoryFile("Assets", "config.yaml-sample")),
                (Schema: RepositoryFile("Addons", "WindowsMonitor", "config.schema.json"), Config: RepositoryFile("Addons", "WindowsMonitor", "config.yaml")),
                (Schema: Path.Combine(processMonitor, "config.schema.json"), Config: Path.Combine(processMonitor, "config.yaml"))
            };
            foreach (var (schema, config) in files)
                AssertValid(SchemaNode.Load(schema), File.ReadAllText(config), config);

            SchemaNode monitorsSchema = SchemaNode.Load(Path.Combine(processMonitor, "config.schema.json")).GetProperty("monitors");
            string[] templates = Directory.GetFiles(Path.Combine(processMonitor, "Assets", "apps"), "*.yaml");
            Assert.AreEqual(15, templates.Length);
            foreach (string template in templates)
                AssertValid(monitorsSchema.AdditionalProperties, File.ReadAllText(template), template);
        }

        [TestMethod]
        public void IncludedMonitorsAreValidatedAgainstTheMonitorSchema()
        {
            SchemaNode schema = SchemaNode.Load(RepositoryFile("Addons", "ProcessMonitor", "config.schema.json"));
            var templates = new Dictionary<string, string>
            {
                ["apps/Chrome.yaml"] = File.ReadAllText(RepositoryFile("Addons", "ProcessMonitor", "Assets", "apps", "Chrome.yaml")),
                ["apps/Broken.yaml"] = "processes:\n  - broken\nconfigs:\n  enabled: maybe\n  compareType: 7\n"
            };
            var document = new YamlTextDocument(
                "enabled: true\nmonitors:\n  Chrome: !include apps/Chrome.yaml\n  Broken: !include apps/Broken.yaml\n  Inline:\n    configs:\n      interval: 0\n");

            List<string> errors = SchemaValidator.Validate(schema, document, (fileName, entrySchema) => new YamlTextDocument(templates[fileName]), reportUnknownKeys: true);

            CollectionAssert.AreEquivalent(new[]
            {
                "apps/Broken.yaml: configs.interval: required.",
                "apps/Broken.yaml: configs.enabled: 'maybe' is not true or false.",
                "apps/Broken.yaml: configs.compareType: '7' is not one of 0, 1, 2, 3, 4.",
                "monitors.Inline.configs.interval: 0 is outside 1 to any."
            }, errors);
        }

        [TestMethod]
        public void MqttSchemaDefaultsMatchTheServiceDefaults()
        {
            // Every group exists but sets nothing, so each value falls back to the service default.
            const string yaml = "mqtt:\n  tcp:\n    tlsConfig:\n      unused: 1\n  websocket:\n    tlsConfig:\n      unused: 1\n" +
                                "  messages:\n    unused: 1\n  lwt:\n    unused: 1\n  discovery:\n    unused: 1\n";
            object settings = new DeserializerBuilder().Build().Deserialize<object>(yaml);
            MqttConfig config = MqttConfig.FromConfiguration(Configuration.BuildConfiguration(null, settings).GetValue("mqtt"));
            var serviceDefaults = new Dictionary<string, object>
            {
                ["tcp.enabled"] = config.TCP.Enabled,
                ["tcp.hostname"] = config.TCP.Hostname,
                ["tcp.port"] = config.TCP.Port,
                ["tcp.secure"] = config.TCP.Secure,
                ["tcp.tlsConfig.allowUntrustedCertificates"] = config.TCP.TlsConfig.AllowUntrustedCertificates,
                ["tcp.tlsConfig.ignoreCertificateChainErrors"] = config.TCP.TlsConfig.IgnoreCertificateChainErrors,
                ["tcp.tlsConfig.ignoreCertificateRevocationErrors"] = config.TCP.TlsConfig.IgnoreCertificateRevocationErrors,
                ["websocket.enabled"] = config.WebSocket.Enabled,
                ["websocket.secure"] = config.WebSocket.Secure,
                ["websocket.tlsConfig.allowUntrustedCertificates"] = config.WebSocket.TlsConfig.AllowUntrustedCertificates,
                ["websocket.tlsConfig.ignoreCertificateChainErrors"] = config.WebSocket.TlsConfig.IgnoreCertificateChainErrors,
                ["websocket.tlsConfig.ignoreCertificateRevocationErrors"] = config.WebSocket.TlsConfig.IgnoreCertificateRevocationErrors,
                ["prefix"] = config.Prefix,
                ["globalPrefix"] = config.GlobalPrefix,
                ["cleanSession"] = config.CleanSession,
                ["keepAlivePeriod"] = config.KeepAlivePeriod,
                ["autoReconnectDelay"] = config.AutoReconnectDelay,
                ["maxPendingMessages"] = config.MaxPendingMessages,
                ["messages.qos"] = config.Messages.QoS,
                ["messages.retain"] = config.Messages.Retain,
                ["lwt.enabled"] = config.LWT.Enabled,
                ["lwt.qos"] = config.LWT.QoS,
                ["lwt.retain"] = config.LWT.Retain,
                ["lwt.connectMsg"] = config.LWT.ConnectMessage,
                ["lwt.disconnectMsg"] = config.LWT.DisconnectMessage,
                ["discovery.enabled"] = config.Discovery.Enabled,
                ["discovery.topicPrefix"] = config.Discovery.TopicPrefix,
                ["discovery.domainPrefix"] = config.Discovery.DomainPrefix
            };

            var schemaDefaults = new Dictionary<string, string>();
            CollectDefaults(SchemaNode.Load(RepositoryFile("Assets", "configuration.schema.json")).GetProperty("mqtt"), string.Empty, schemaDefaults);

            CollectionAssert.AreEquivalent(serviceDefaults.Keys, schemaDefaults.Keys);
            foreach (var (path, value) in serviceDefaults)
                Assert.AreEqual(Convert.ToString(value, CultureInfo.InvariantCulture).ToLowerInvariant(), schemaDefaults[path].ToLowerInvariant(), path);
        }

        private static void CollectDefaults(SchemaNode node, string path, Dictionary<string, string> defaults)
        {
            foreach (var (name, property) in node.Properties)
            {
                string propertyPath = path.Length == 0 ? name : path + "." + name;
                if (property.Default != null)
                    defaults.Add(propertyPath, property.Default);
                CollectDefaults(property, propertyPath, defaults);
            }
        }

        [TestMethod]
        public void SecureWebSocketConnectionsUseTheWebSocketTlsSettings()
        {
            var config = new MqttConfig
            {
                TCP = new MqttConfig.TCPConfig { Enabled = false, TlsConfig = new MqttConfig.TlsConfig { AllowUntrustedCertificates = false } },
                WebSocket = new MqttConfig.WebSocketConfig
                {
                    Enabled = true,
                    Secure = true,
                    URI = "broker.local:8081/mqtt",
                    TlsConfig = new MqttConfig.TlsConfig { AllowUntrustedCertificates = true, IgnoreCertificateChainErrors = true }
                }
            };

            IMqttClientOptions options = MqttConnectionOptions.CreateBuilder(config, out string error).Build();

            Assert.IsNull(error);
            Assert.IsTrue(options.ChannelOptions.TlsOptions.UseTls);
            Assert.IsTrue(options.ChannelOptions.TlsOptions.AllowUntrustedCertificates);
            Assert.IsTrue(options.ChannelOptions.TlsOptions.IgnoreCertificateChainErrors);
        }

        [TestMethod]
        [Timeout(60000)]
        public void EditingAnIncludedFileReloadsTheConfiguration()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            Directory.CreateDirectory(Path.Combine(directory, "apps"));
            string path = Path.Combine(directory, "config.yaml");
            File.WriteAllText(Path.Combine(directory, "apps", "First.yaml"), "configs:\n  interval: 10\n");
            File.WriteAllText(Path.Combine(directory, "apps", "Second.yaml"), "configs:\n  interval: 30\n");
            File.WriteAllText(path, "monitors:\n  First: !include apps/First.yaml\n");
            var configs = ConfigurationManager.GetInstance();
            using (var reload = new AutoResetEvent(false))
            {
                ConfigurationManager.ConfigReloadedHandler onReload = (sender, e) => reload.Set();
                try
                {
                    Assert.AreEqual(10, configs.GetConfiguration(path).GetValue("monitors:First:configs:interval", 0));
                    configs.SetReloadHandler(path, onReload);

                    File.WriteAllText(Path.Combine(directory, "apps", "First.yaml"), "configs:\n  interval: 20\n");
                    Assert.IsTrue(reload.WaitOne(TimeSpan.FromSeconds(15)), "Editing the included file did not reload the configuration.");
                    Assert.AreEqual(20, configs.GetConfiguration(path).GetValue("monitors:First:configs:interval", 0));

                    // The reload ignores changes for a few seconds, so wait before including another file.
                    Thread.Sleep(TimeSpan.FromSeconds(4));
                    File.WriteAllText(path, "monitors:\n  Second: !include apps/Second.yaml\n");
                    Assert.IsTrue(reload.WaitOne(TimeSpan.FromSeconds(15)), "Editing the configuration did not reload it.");

                    Thread.Sleep(TimeSpan.FromSeconds(4));
                    File.WriteAllText(Path.Combine(directory, "apps", "Second.yaml"), "configs:\n  interval: 40\n");
                    Assert.IsTrue(reload.WaitOne(TimeSpan.FromSeconds(15)), "Editing a newly included file did not reload the configuration.");
                    Assert.AreEqual(40, configs.GetConfiguration(path).GetValue("monitors:Second:configs:interval", 0));
                }
                finally
                {
                    configs.RemoveReloadHandler(path, onReload);
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void AssertValid(SchemaNode schema, string yaml, string fileName)
        {
            List<string> errors = SchemaValidator.Validate(schema, new YamlTextDocument(yaml), (include, entrySchema) => throw new AssertFailedException($"Unexpected include {include}"), reportUnknownKeys: true);
            Assert.AreEqual(0, errors.Count, $"{fileName}:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
        }
    }
}
