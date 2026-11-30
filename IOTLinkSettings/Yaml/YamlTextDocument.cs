using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using YamlDotNet.RepresentationModel;

namespace IOTLinkSettings.Yaml
{
    /// <summary>
    /// YAML text edited in place. Changing a value rewrites only that value, so comments,
    /// ordering and formatting elsewhere in the file are kept.
    /// </summary>
    internal sealed class YamlTextDocument
    {
        internal const string IncludeTag = "!include";

        private YamlMappingNode _root;

        public string Text { get; private set; }

        public YamlTextDocument(string text)
        {
            SetText(text);
        }

        /// <summary>
        /// Replace the whole text. Throws <see cref="YamlDotNet.Core.YamlException"/> when it is not valid YAML.
        /// </summary>
        public void SetText(string text)
        {
            var stream = new YamlStream();
            stream.Load(new StringReader(text));
            YamlNode root = stream.Documents.Count == 0 ? null : stream.Documents[0].RootNode;
            if (root != null && !IsEmptyScalar(root) && root is not YamlMappingNode)
                throw new InvalidDataException("The file must contain settings in the form 'name: value' at the top level.");

            _root = root as YamlMappingNode;
            Text = text;
        }

        public YamlNode Find(IReadOnlyList<string> path)
        {
            YamlNode node = _root;
            foreach (string key in path)
            {
                if (node is not YamlMappingNode mapping || !mapping.Children.TryGetValue(new YamlScalarNode(key), out node))
                    return null;
            }
            return node;
        }

        /// <summary>
        /// Scalar value at the path, or null when it is missing, empty or not a single value.
        /// </summary>
        public string GetValue(IReadOnlyList<string> path)
        {
            return Find(path) is YamlScalarNode scalar && !IsEmptyScalar(scalar) && scalar.Tag != IncludeTag ? scalar.Value : null;
        }

        public IReadOnlyList<string> GetSequence(IReadOnlyList<string> path)
        {
            if (Find(path) is not YamlSequenceNode sequence)
                return Array.Empty<string>();

            return sequence.Children.OfType<YamlScalarNode>().Where(item => !IsEmptyScalar(item)).Select(item => item.Value).ToList();
        }

        public IReadOnlyList<string> GetKeys(IReadOnlyList<string> path)
        {
            if (Find(path) is not YamlMappingNode mapping)
                return Array.Empty<string>();

            return mapping.Children.Keys.OfType<YamlScalarNode>().Select(key => key.Value).ToList();
        }

        /// <summary>
        /// File name of an !include value at the path, or null when the value is not an include.
        /// </summary>
        public string GetInclude(IReadOnlyList<string> path)
        {
            return Find(path) is YamlScalarNode scalar && scalar.Tag == IncludeTag ? scalar.Value : null;
        }

        /// <summary>
        /// Set a single value, creating missing parent groups. Null or empty clears the value.
        /// </summary>
        public void SetValue(IReadOnlyList<string> path, string value)
        {
            var style = (Find(path) as YamlScalarNode)?.Style ?? YamlDotNet.Core.ScalarStyle.Plain;
            string formatted = FormatScalar(value, style);
            ReplaceValue(path, indent => formatted.Length == 0 ? string.Empty : " " + formatted);
        }

        public void SetInclude(IReadOnlyList<string> path, string fileName)
        {
            string formatted = FormatScalar(fileName, YamlDotNet.Core.ScalarStyle.Plain);
            ReplaceValue(path, indent => " " + IncludeTag + " " + formatted);
        }

        /// <summary>
        /// Write a list as a block sequence. An empty list clears the value.
        /// </summary>
        public void SetSequence(IReadOnlyList<string> path, IReadOnlyList<string> items)
        {
            ReplaceValue(path, indent => string.Concat(items.Select(item =>
                NewLine + new string(' ', indent + 2) + "- " + FormatScalar(item, YamlDotNet.Core.ScalarStyle.Plain))));
        }

        /// <summary>
        /// Remove a setting together with its nested values.
        /// </summary>
        public void Remove(IReadOnlyList<string> path)
        {
            if (Find(path) == null)
                return;

            var (key, value) = FindEntry(path);
            int start = LineStart(key.Start.Index);
            if (Text.Substring(start, key.Start.Index - start).Trim().Length != 0)
                throw new InvalidOperationException($"'{string.Join(".", path)}' shares its line with other YAML. Edit it in the YAML editor.");

            int end = LineEnd(ContentEnd(value, path));
            if (end < Text.Length)
                end += Text[end] == '\r' && end + 1 < Text.Length && Text[end + 1] == '\n' ? 2 : 1;

            Splice(start, end, string.Empty);
        }

        private string NewLine => Text.Contains("\r\n") ? "\r\n" : Text.Contains('\n') ? "\n" : Environment.NewLine;

        /// <summary>
        /// Replace the value of the setting at the path with text rendered for the key's indentation.
        /// The rendered text follows the colon, so it starts with a space or a line break.
        /// </summary>
        private void ReplaceValue(IReadOnlyList<string> path, Func<int, string> render)
        {
            if (Find(path) != null)
            {
                var (key, value) = FindEntry(path);
                int indent = key.Start.Column - 1;
                int colonEnd = IndexAfterColon(key);
                if (IsEmptyScalar(value))
                {
                    int end = SkipInlineSpaces(value.Start.Index);
                    string rendered = render(indent);
                    bool comment = end < Text.Length && Text[end] == '#';
                    Splice(value.Start.Index, end, comment && rendered.Length > 0 ? rendered + " " : rendered);
                }
                else
                {
                    Splice(colonEnd, ContentEnd(value, path), render(indent));
                }
                return;
            }

            // Find the deepest existing group and add the missing keys below it.
            int depth = path.Count - 1;
            while (depth > 0 && Find(path.Take(depth).ToList()) == null)
                depth--;

            IReadOnlyList<string> parentPath = path.Take(depth).ToList();
            YamlNode parent = Find(parentPath);
            int childIndent;
            int insertAt;
            if (parent == null)
            {
                childIndent = 0;
                insertAt = Text.Length;
            }
            else if (parent is YamlMappingNode mapping && mapping.Children.Count > 0)
            {
                childIndent = mapping.Children.Keys.First().Start.Column - 1;
                insertAt = LineEnd(ContentEnd(mapping, parentPath));
            }
            else if (IsEmptyScalar(parent) && depth > 0)
            {
                var (parentKey, _) = FindEntry(parentPath);
                childIndent = parentKey.Start.Column - 1 + 2;
                insertAt = LineEnd(parentKey.Start.Index);
            }
            else
            {
                throw new InvalidOperationException($"'{string.Join(".", parentPath)}' is a single value and cannot hold '{path[depth]}'.");
            }

            var text = new StringBuilder();
            for (int i = depth; i < path.Count; i++)
            {
                int indent = childIndent + (i - depth) * 2;
                text.Append(NewLine).Append(' ', indent).Append(FormatScalar(path[i], YamlDotNet.Core.ScalarStyle.Plain)).Append(':');
                if (i == path.Count - 1)
                    text.Append(render(indent));
            }

            string inserted = text.ToString();
            if (insertAt == Text.Length)
            {
                // Appending to the end of the file: keep a single trailing line break.
                bool endsWithNewLine = Text.EndsWith("\n");
                inserted = (endsWithNewLine || Text.Length == 0 ? inserted.Substring(NewLine.Length) : inserted) + (endsWithNewLine ? NewLine : string.Empty);
            }
            Splice(insertAt, insertAt, inserted);
        }

        private (YamlScalarNode Key, YamlNode Value) FindEntry(IReadOnlyList<string> path)
        {
            var mapping = (YamlMappingNode)Find(path.Take(path.Count - 1).ToList());
            RequireBlockStyle(mapping, path.Take(path.Count - 1).ToList());
            var entry = mapping.Children.First(pair => pair.Key is YamlScalarNode scalar && scalar.Value == path[path.Count - 1]);
            return ((YamlScalarNode)entry.Key, entry.Value);
        }

        /// <summary>
        /// Index just past the last character of a value, excluding trailing comments and line breaks.
        /// </summary>
        private static int ContentEnd(YamlNode node, IReadOnlyList<string> path)
        {
            switch (node)
            {
                case YamlScalarNode scalar:
                    return IsEmptyScalar(scalar) ? scalar.Start.Index : scalar.End.Index;
                case YamlSequenceNode sequence:
                    RequireBlockStyle(sequence, path);
                    return sequence.Children.Count == 0 ? sequence.Start.Index : ContentEnd(sequence.Children.Last(), path);
                case YamlMappingNode mapping:
                    RequireBlockStyle(mapping, path);
                    return mapping.Children.Count == 0 ? mapping.Start.Index : ContentEnd(mapping.Children.Last().Value, path);
                default:
                    throw new InvalidOperationException($"'{string.Join(".", path)}' uses YAML aliases. Edit it in the YAML editor.");
            }
        }

        private static void RequireBlockStyle(YamlNode node, IReadOnlyList<string> path)
        {
            bool flow = node is YamlMappingNode { Style: YamlDotNet.Core.Events.MappingStyle.Flow } ||
                        node is YamlSequenceNode { Style: YamlDotNet.Core.Events.SequenceStyle.Flow };
            if (flow)
                throw new InvalidOperationException($"'{string.Join(".", path)}' is written inline with [ ] or {{ }}. Edit it in the YAML editor.");
        }

        private static bool IsEmptyScalar(YamlNode node)
        {
            return node is YamlScalarNode scalar && scalar.Value.Length == 0 &&
                   scalar.Style == YamlDotNet.Core.ScalarStyle.Plain && string.IsNullOrEmpty(scalar.Tag);
        }

        private int IndexAfterColon(YamlScalarNode key)
        {
            return Text.IndexOf(':', key.End.Index) + 1;
        }

        private int SkipInlineSpaces(int index)
        {
            while (index < Text.Length && (Text[index] == ' ' || Text[index] == '\t'))
                index++;
            return index;
        }

        private int LineStart(int index)
        {
            return Text.LastIndexOf('\n', Math.Max(index - 1, 0)) + 1;
        }

        private int LineEnd(int index)
        {
            int end = Text.IndexOfAny(new[] { '\r', '\n' }, index);
            return end < 0 ? Text.Length : end;
        }

        private void Splice(int start, int end, string replacement)
        {
            SetText(Text.Substring(0, start) + replacement + Text.Substring(end));
        }

        /// <summary>
        /// Format a value for YAML, keeping quoted values quoted and quoting plain values only when needed.
        /// </summary>
        internal static string FormatScalar(string value, YamlDotNet.Core.ScalarStyle style)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            if (style == YamlDotNet.Core.ScalarStyle.SingleQuoted)
                return "'" + value.Replace("'", "''") + "'";

            if (style != YamlDotNet.Core.ScalarStyle.DoubleQuoted && IsPlainSafe(value))
                return value;

            var quoted = new StringBuilder("\"");
            foreach (char c in value)
            {
                quoted.Append(c switch
                {
                    '"' => "\\\"",
                    '\\' => "\\\\",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    '\t' => "\\t",
                    _ when c < ' ' => $"\\x{(int)c:X2}",
                    _ => c.ToString()
                });
            }
            return quoted.Append('"').ToString();
        }

        private static bool IsPlainSafe(string value)
        {
            const string indicators = "-?:,[]{}#&*!|>'\"%@`";
            return value.Trim() == value &&
                   indicators.IndexOf(value[0]) < 0 &&
                   !value.Contains(": ") && !value.Contains(" #") && !value.EndsWith(":") &&
                   !value.Any(char.IsControl) &&
                   value is not ("~" or "null" or "Null" or "NULL");
        }
    }
}
