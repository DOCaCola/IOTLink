using IOTLinkSettings.Schema;
using IOTLinkSettings.Yaml;
using System;
using System.IO;
using System.Linq;
using System.Text;
using YamlDotNet.Core;

namespace IOTLinkSettings
{
    /// <summary>
    /// A YAML settings file with its unsaved edits.
    /// </summary>
    internal sealed class SettingsFile
    {
        private bool _hasByteOrderMark;

        /// <summary>
        /// Text from the YAML editor that does not parse. It is kept until it is fixed or reverted.
        /// </summary>
        private string _invalidText;

        public string Path { get; }

        /// <summary>
        /// Schema for the file, or null when its add-on ships none.
        /// </summary>
        public SchemaNode Schema { get; }

        /// <summary>
        /// Any saved change needs a service restart, as with add-on manifests.
        /// </summary>
        public bool AlwaysRequiresRestart { get; }

        /// <summary>
        /// Last valid parsed document, or null when the file on disk is not valid YAML.
        /// </summary>
        public YamlTextDocument Document { get; private set; }

        /// <summary>
        /// Why the current text is not valid YAML, or null when it is valid.
        /// </summary>
        public string ParseError { get; private set; }

        public string Text => _invalidText ?? Document?.Text ?? SavedText;

        public string SavedText { get; private set; }

        public bool IsDirty => Text != SavedText;

        /// <summary>
        /// Raised after every change to the text.
        /// </summary>
        public event EventHandler Changed;

        /// <summary>
        /// Raised after the text was replaced by the file on disk, so views of it need rebuilding.
        /// </summary>
        public event EventHandler Reloaded;

        public SettingsFile(string path, SchemaNode schema, bool alwaysRequiresRestart = false)
        {
            Path = path;
            Schema = schema;
            AlwaysRequiresRestart = alwaysRequiresRestart;
            Reload();
        }

        public string FileName => System.IO.Path.GetFileName(Path);

        public void Edit(Action<YamlTextDocument> change)
        {
            change(Document);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Replace the whole text. Text that is not valid YAML is kept with its <see cref="ParseError"/>,
        /// while <see cref="Document"/> keeps the last valid version.
        /// </summary>
        public void SetText(string text)
        {
            try
            {
                if (Document != null)
                    Document.SetText(text);
                else
                    Document = new YamlTextDocument(text);

                _invalidText = null;
                ParseError = null;
            }
            catch (Exception ex) when (ex is YamlException or InvalidDataException)
            {
                _invalidText = text;
                ParseError = ex.Message;
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Discard edits and read the file from disk.
        /// </summary>
        public void Reload()
        {
            SavedText = ReadDisk(out _hasByteOrderMark);
            _invalidText = null;
            try
            {
                Document = new YamlTextDocument(SavedText);
                ParseError = null;
            }
            catch (Exception ex) when (ex is YamlException or InvalidDataException)
            {
                Document = null;
                ParseError = ex.Message;
            }
            Changed?.Invoke(this, EventArgs.Empty);
            Reloaded?.Invoke(this, EventArgs.Empty);
        }

        public bool ChangedOnDisk()
        {
            return ReadDisk(out _) != SavedText;
        }

        /// <summary>
        /// Whether saving the current edits changes a setting that only applies after a service restart.
        /// </summary>
        public bool NeedsRestartToApply()
        {
            if (!IsDirty)
                return false;
            if (AlwaysRequiresRestart)
                return true;
            if (Schema == null)
                return false;

            YamlTextDocument saved;
            try
            {
                saved = new YamlTextDocument(SavedText);
            }
            catch (Exception ex) when (ex is YamlException or InvalidDataException)
            {
                return false;
            }
            return Schema.GetRestartRequiredPaths().Any(path => saved.GetValue(path) != Document.GetValue(path));
        }

        /// <summary>
        /// Write the file through a temporary file so the service never reads a partial file.
        /// The previous version is kept next to it with a .bak extension.
        /// </summary>
        public void Save()
        {
            string temporary = Path + ".tmp";
            try
            {
                File.WriteAllText(temporary, Text, new UTF8Encoding(_hasByteOrderMark));
                File.Replace(temporary, Path, Path + ".bak");
            }
            finally
            {
                File.Delete(temporary);
            }
            SavedText = Text;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private string ReadDisk(out bool hasByteOrderMark)
        {
            byte[] bytes = File.ReadAllBytes(Path);
            byte[] preamble = Encoding.UTF8.GetPreamble();
            hasByteOrderMark = bytes.AsSpan().StartsWith(preamble);
            int offset = hasByteOrderMark ? preamble.Length : 0;
            return Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
        }
    }
}
