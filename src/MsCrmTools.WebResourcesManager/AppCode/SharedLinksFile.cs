using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace MscrmTools.WebresourcesManager.AppCode
{
    /// <summary>
    /// Links between web resources and local files, saved in a file of the repo with paths
    /// relative to that file so that every teammate gets the same links
    /// </summary>
    [XmlRoot("WebResourcesManagerLinks")]
    public class SharedLinksFile
    {
        public const string DefaultFileName = "webresources.links.xml";

        /// <summary>Command run before pushing, in the folder of this file</summary>
        public string BuildCommand { get; set; }

        [XmlArrayItem("Folder")]
        public List<SharedFolderLink> Folders { get; set; } = new List<SharedFolderLink>();

        [XmlArrayItem("Link")]
        public List<SharedFileLink> Links { get; set; } = new List<SharedFileLink>();

        /// <summary>
        /// Reads a links file. Throws when it is not valid XML or declares a DTD
        /// </summary>
        public static SharedLinksFile Load(string path)
        {
            // The file comes from a repo: no DTD, so no external entities
            var readerSettings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (var reader = XmlReader.Create(path, readerSettings))
            {
                return (SharedLinksFile)new XmlSerializer(typeof(SharedLinksFile)).Deserialize(reader);
            }
        }

        /// <summary>Full path of a file or folder stored relative to the links file</summary>
        public static string ToFullPath(string linksFilePath, string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath)) return null;

            // Only files of the repo: a links file can't point the tool at other files of the machine
            return PathSafety.CombineInside(Path.GetDirectoryName(Path.GetFullPath(linksFilePath)), relativePath);
        }

        /// <summary>Path relative to the links file, with forward slashes so that it reads the same on every machine</summary>
        public static string ToRelativePath(string linksFilePath, string fullPath)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(linksFilePath)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var folderUri = new Uri(folder);
            var fileUri = new Uri(Path.GetFullPath(fullPath));

            // Another drive: a relative path isn't possible
            if (!string.Equals(folderUri.Scheme, fileUri.Scheme, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetPathRoot(folder), Path.GetPathRoot(fullPath), StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFullPath(fullPath).Replace('\\', '/');
            }

            return Uri.UnescapeDataString(folderUri.MakeRelativeUri(fileUri).ToString());
        }

        /// <summary>
        /// Path, relative to the links file, of the file linked to a web resource; null when not listed
        /// </summary>
        public string GetFile(string webresourceName)
        {
            return Links.FirstOrDefault(l => string.Equals(l.Name, webresourceName, StringComparison.OrdinalIgnoreCase))?.Path;
        }

        /// <summary>
        /// Path, relative to the links file, of the folder linked to a web resource folder; null when not listed
        /// </summary>
        public string GetFolder(string resourcePath)
        {
            return Folders.FirstOrDefault(l => string.Equals(l.Name, resourcePath, StringComparison.OrdinalIgnoreCase))?.Path;
        }

        /// <summary>
        /// Writes the file sorted by name, so that changes read well in a diff, through a temporary file
        /// </summary>
        public void Save(string path)
        {
            Links = Links.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Folders = Folders.OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ToList();

            var temp = path + ".tmp";
            using (var stream = File.Create(temp))
            {
                // No xsi/xsd declarations: the file is read and merged by people too
                var namespaces = new XmlSerializerNamespaces();
                namespaces.Add(string.Empty, string.Empty);
                new XmlSerializer(typeof(SharedLinksFile)).Serialize(stream, this, namespaces);
            }

            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        /// <summary>
        /// Links a web resource to a file; a null path removes the link
        /// </summary>
        public void SetFile(string webresourceName, string relativePath)
        {
            Links.RemoveAll(l => string.Equals(l.Name, webresourceName, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(relativePath))
            {
                Links.Add(new SharedFileLink { Name = webresourceName, Path = relativePath });
            }
        }

        /// <summary>
        /// Links a web resource folder to a local folder; a null path removes the link
        /// </summary>
        public void SetFolder(string resourcePath, string relativePath)
        {
            Folders.RemoveAll(l => string.Equals(l.Name, resourcePath, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(relativePath))
            {
                Folders.Add(new SharedFolderLink { Name = resourcePath, Path = relativePath });
            }
        }
    }

    /// <summary>
    /// A web resource and its file, relative to the links file
    /// </summary>
    public class SharedFileLink
    {
        [XmlAttribute] public string Name { get; set; }
        [XmlAttribute] public string Path { get; set; }
    }

    /// <summary>
    /// A web resource folder (for example new_/scripts) and its local folder, relative to the links file
    /// </summary>
    public class SharedFolderLink
    {
        [XmlAttribute] public string Name { get; set; }
        [XmlAttribute] public string Path { get; set; }
    }
}
