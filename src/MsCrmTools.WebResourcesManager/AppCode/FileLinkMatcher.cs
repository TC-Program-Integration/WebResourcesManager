using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MscrmTools.WebresourcesManager.AppCode
{
    /// <summary>
    /// The file proposed for one web resource by <see cref="FileLinkMatcher"/>
    /// </summary>
    public class FileLinkMatch
    {
        public List<string> Candidates { get; } = new List<string>();
        /// <summary>
        /// The best matching file, or null when there is none or several match equally
        /// </summary>
        public string FilePath { get; set; }
        /// <summary>
        /// True when several files match equally well: the user has to pick one
        /// </summary>
        public bool IsAmbiguous => FilePath == null && Candidates.Count > 1;
        /// <summary>
        /// Full name of the web resource, for example new_/scripts/form.js
        /// </summary>
        public string WebresourceName { get; set; }
    }

    /// <summary>
    /// Finds the local file that best matches each web resource name inside a folder.
    /// A file matches when its name equals the last part of the web resource name; when
    /// several files match, the one sharing the most trailing folders with the web
    /// resource name wins (for example "new_/scripts/form.js" prefers "...\scripts\form.js").
    /// </summary>
    public static class FileLinkMatcher
    {
        private static readonly string[] SkippedFolders = { "node_modules", ".git", ".vs", "bin", "obj" };

        /// <summary>
        /// Lists the files under a folder, skipping node_modules, .git, .vs, bin and obj, and folders that can't be read
        /// </summary>
        public static List<string> GetFiles(string folder)
        {
            var files = new List<string>();
            var folders = new Stack<string>();
            folders.Push(folder);

            while (folders.Count > 0)
            {
                var current = folders.Pop();
                try
                {
                    files.AddRange(Directory.GetFiles(current));

                    foreach (var subFolder in Directory.GetDirectories(current))
                    {
                        if (!SkippedFolders.Contains(Path.GetFileName(subFolder), StringComparer.OrdinalIgnoreCase))
                        {
                            folders.Push(subFolder);
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                }
                catch (IOException)
                {
                }
            }

            return files;
        }

        /// <summary>
        /// Proposes a file for each web resource name among the given files
        /// </summary>
        public static List<FileLinkMatch> Match(IEnumerable<string> webresourceNames, IEnumerable<string> files)
        {
            var filesByName = files
                .GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var filesByNameWithoutExtension = files
                .GroupBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var matches = new List<FileLinkMatch>();

            foreach (var name in webresourceNames)
            {
                var match = new FileLinkMatch { WebresourceName = name };
                matches.Add(match);

                var nameParts = name.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (nameParts.Length == 0) continue;

                var fileName = nameParts.Last();

                if (!filesByName.TryGetValue(fileName, out var candidates)
                    && (Path.HasExtension(fileName) || !filesByNameWithoutExtension.TryGetValue(fileName, out candidates)))
                {
                    continue;
                }

                var scored = candidates
                    .Select(c => new { File = c, Score = CountMatchingTrailingFolders(nameParts, c) })
                    .OrderByDescending(c => c.Score)
                    .ToList();

                var bestScore = scored[0].Score;
                var best = scored.Where(c => c.Score == bestScore).Select(c => c.File).ToList();

                match.Candidates.AddRange(best);
                if (best.Count == 1)
                {
                    match.FilePath = best[0];
                }
            }

            return matches;
        }

        /// <summary>
        /// Number of folders, from the end, shared by the web resource name and the file path
        /// </summary>
        private static int CountMatchingTrailingFolders(string[] nameParts, string filePath)
        {
            var folder = Path.GetDirectoryName(filePath);
            var score = 0;

            for (var i = nameParts.Length - 2; i >= 0 && !string.IsNullOrEmpty(folder); i--)
            {
                if (!string.Equals(Path.GetFileName(folder), nameParts[i], StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                score++;
                folder = Path.GetDirectoryName(folder);
            }

            return score;
        }
    }
}
