using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace IOTLinkSettings.Schema
{
    /// <summary>
    /// One setting or group of settings described by a config.schema.json file.
    /// The files use a subset of JSON Schema plus a few x- keywords for the settings window.
    /// </summary>
    internal sealed class SchemaNode
    {
        public string Type { get; private init; }
        public string Title { get; private init; }
        public string Description { get; private init; }

        /// <summary>
        /// "password" masks the value, "file" adds a Browse button.
        /// </summary>
        public string Format { get; private init; }

        public string Pattern { get; private init; }

        /// <summary>
        /// Default as YAML scalar text, for example "true", "10" or "GB".
        /// </summary>
        public string Default { get; private init; }

        public IReadOnlyList<string> EnumValues { get; private init; } = Array.Empty<string>();
        public IReadOnlyList<string> EnumNames { get; private init; } = Array.Empty<string>();
        public long? Minimum { get; private init; }
        public long? Maximum { get; private init; }
        public IReadOnlyList<KeyValuePair<string, SchemaNode>> Properties { get; private init; } = Array.Empty<KeyValuePair<string, SchemaNode>>();
        public IReadOnlyList<string> Required { get; private init; } = Array.Empty<string>();

        /// <summary>
        /// Schema for the values of a group whose keys are chosen by the user, such as process monitors.
        /// </summary>
        public SchemaNode AdditionalProperties { get; private init; }

        public SchemaNode Items { get; private init; }

        /// <summary>
        /// Changing this value only takes effect after the service restarts.
        /// </summary>
        public bool RestartRequired { get; private init; }

        /// <summary>
        /// File pattern, relative to the configuration file, of templates that can be added with !include.
        /// </summary>
        public string Templates { get; private init; }

        /// <summary>
        /// Values written for a new entry. "{name}" is replaced with the entry name.
        /// </summary>
        public JsonObject NewEntry { get; private init; }

        /// <summary>
        /// Offer a list of running processes when editing this list.
        /// </summary>
        public bool ProcessPicker { get; private init; }

        public static SchemaNode Load(string path)
        {
            return Parse(JsonNode.Parse(File.ReadAllText(path)).AsObject());
        }

        public SchemaNode GetProperty(string name)
        {
            return Properties.FirstOrDefault(property => property.Key == name).Value;
        }

        /// <summary>
        /// Paths, relative to this node, of settings that need a service restart.
        /// </summary>
        public IEnumerable<IReadOnlyList<string>> GetRestartRequiredPaths()
        {
            foreach (var property in Properties)
            {
                if (property.Value.RestartRequired)
                    yield return new[] { property.Key };

                foreach (var path in property.Value.GetRestartRequiredPaths())
                    yield return path.Prepend(property.Key).ToList();
            }
        }

        private static SchemaNode Parse(JsonObject json)
        {
            return new SchemaNode
            {
                Type = (string)json["type"],
                Title = (string)json["title"],
                Description = (string)json["description"],
                Format = (string)json["format"],
                Pattern = (string)json["pattern"],
                Default = json["default"] is JsonValue value ? ToScalarText(value) : null,
                EnumValues = json["enum"]?.AsArray().Select(item => ToScalarText(item.AsValue())).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>(),
                EnumNames = json["x-enumNames"]?.AsArray().Select(item => (string)item).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>(),
                Minimum = (long?)json["minimum"],
                Maximum = (long?)json["maximum"],
                Properties = json["properties"]?.AsObject().Select(property =>
                    new KeyValuePair<string, SchemaNode>(property.Key, Parse(property.Value.AsObject()))).ToList()
                    ?? (IReadOnlyList<KeyValuePair<string, SchemaNode>>)Array.Empty<KeyValuePair<string, SchemaNode>>(),
                Required = json["required"]?.AsArray().Select(item => (string)item).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>(),
                AdditionalProperties = json["additionalProperties"] is JsonObject additional ? Parse(additional) : null,
                Items = json["items"] is JsonObject items ? Parse(items) : null,
                RestartRequired = (bool?)json["x-restartRequired"] ?? false,
                Templates = (string)json["x-templates"],
                NewEntry = json["x-newEntry"]?.AsObject(),
                ProcessPicker = (bool?)json["x-processPicker"] ?? false
            };
        }

        internal static string ToScalarText(JsonValue value)
        {
            return value.GetValueKind() switch
            {
                System.Text.Json.JsonValueKind.True => "true",
                System.Text.Json.JsonValueKind.False => "false",
                System.Text.Json.JsonValueKind.Number => value.GetValue<decimal>().ToString(CultureInfo.InvariantCulture),
                _ => value.GetValue<string>()
            };
        }
    }
}
