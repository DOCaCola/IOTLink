using System.Collections.Generic;
using YamlDotNet.Serialization;

namespace IOTLinkAPI.Common.Yaml
{
    public class YamlIncludeNodeDeserializerOptions
    {
        public IDeserializer Deserializer { get; set; }

        public string DirectoryName { get; set; }

        /// <summary>
        /// Full paths of the files included while deserializing.
        /// </summary>
        public ISet<string> IncludedFiles { get; } = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
    }
}
