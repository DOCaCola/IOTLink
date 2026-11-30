using IOTLinkSettings.Yaml;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace IOTLinkSettings.Schema
{
    /// <summary>
    /// Checks a settings file against its schema, reading values the way the service does.
    /// </summary>
    internal static class SchemaValidator
    {
        /// <param name="openInclude">Opens a file referenced with !include, relative to the validated file, for the given entry schema</param>
        /// <param name="reportUnknownKeys">Report settings the schema does not describe</param>
        public static List<string> Validate(SchemaNode schema, YamlTextDocument document, Func<string, SchemaNode, YamlTextDocument> openInclude, bool reportUnknownKeys)
        {
            var errors = new List<string>();
            ValidateNode(schema, document, Array.Empty<string>(), openInclude, reportUnknownKeys, errors);
            return errors;
        }

        private static void ValidateNode(SchemaNode schema, YamlTextDocument document, IReadOnlyList<string> path,
            Func<string, SchemaNode, YamlTextDocument> openInclude, bool reportUnknownKeys, List<string> errors)
        {
            YamlNode node = document.Find(path);
            string location = path.Count == 0 ? "File" : string.Join(".", path);
            bool empty = IsUnset(document, path);

            switch (schema.Type)
            {
                case "object":
                    if (empty)
                        return;
                    if (node is not YamlMappingNode)
                    {
                        errors.Add($"{location}: expected a group of settings.");
                        return;
                    }

                    foreach (string name in schema.Required.Where(name => IsUnset(document, path.Append(name).ToList())))
                        errors.Add($"{string.Join(".", path.Append(name))}: required.");

                    foreach (string key in document.GetKeys(path))
                    {
                        var childPath = path.Append(key).ToList();
                        SchemaNode child = schema.GetProperty(key);
                        if (child == null && schema.AdditionalProperties != null)
                        {
                            child = schema.AdditionalProperties;
                            string include = document.GetInclude(childPath);
                            if (include != null)
                            {
                                var included = Validate(child, openInclude(include, child), openInclude, reportUnknownKeys);
                                errors.AddRange(included.Select(error => $"{include}: {error}"));
                                continue;
                            }
                        }

                        if (child != null)
                            ValidateNode(child, document, childPath, openInclude, reportUnknownKeys, errors);
                        else if (reportUnknownKeys)
                            errors.Add($"{string.Join(".", childPath)}: unknown setting.");
                    }
                    break;

                case "array":
                    if (!empty && (node is not YamlSequenceNode sequence || sequence.Children.Any(item => item is not YamlScalarNode)))
                        errors.Add($"{location}: expected a list of values.");
                    break;

                default:
                    if (node is YamlMappingNode or YamlSequenceNode)
                        errors.Add($"{location}: expected a single value.");
                    else if (!empty)
                        ValidateValue(schema, document.GetValue(path), location, errors);
                    break;
            }
        }

        private static bool IsUnset(YamlTextDocument document, IReadOnlyList<string> path)
        {
            YamlNode node = document.Find(path);
            return node == null || (node is YamlScalarNode && document.GetValue(path) == null && document.GetInclude(path) == null);
        }

        private static void ValidateValue(SchemaNode schema, string value, string location, List<string> errors)
        {
            string prefix = location + ": ";
            switch (schema.Type)
            {
                case "boolean" when !bool.TryParse(value, out _):
                    errors.Add($"{prefix}'{value}' is not true or false.");
                    return;

                case "integer":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out int number))
                    {
                        errors.Add($"{prefix}'{value}' is not a whole number.");
                        return;
                    }
                    if (number < schema.Minimum || number > schema.Maximum)
                    {
                        errors.Add($"{prefix}{number} is outside {schema.Minimum?.ToString() ?? "any"} to {schema.Maximum?.ToString() ?? "any"}.");
                        return;
                    }
                    value = number.ToString(CultureInfo.InvariantCulture);
                    break;
            }

            if (schema.EnumValues.Count > 0 && !schema.EnumValues.Contains(value))
                errors.Add($"{prefix}'{value}' is not one of {string.Join(", ", schema.EnumValues)}.");
            else if (schema.Pattern != null && !Regex.IsMatch(value, schema.Pattern))
                errors.Add($"{prefix}'{value}' is not valid. {schema.Description}".TrimEnd());
        }
    }
}
