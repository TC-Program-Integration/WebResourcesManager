using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MscrmTools.WebresourcesManager.AppCode
{
    /// <summary>
    /// What happened to a line between the old and the new text
    /// </summary>
    public enum DiffKind
    {
        Same,
        Removed,
        Added,
        Skipped
    }

    /// <summary>
    /// One line of a diff, with its numbers in the old and the new text
    /// </summary>
    public class DiffLine
    {
        public DiffLine(DiffKind kind, string text, int oldNumber = 0, int newNumber = 0)
        {
            Kind = kind;
            Text = text;
            OldNumber = oldNumber;
            NewNumber = newNumber;
        }

        /// <summary>
        /// Unchanged, added, removed, or a placeholder for skipped unchanged lines
        /// </summary>
        public DiffKind Kind { get; }

        /// <summary>Line number in the new text (1-based), 0 when the line is not in it</summary>
        public int NewNumber { get; }

        /// <summary>Line number in the old text (1-based), 0 when the line is not in it</summary>
        public int OldNumber { get; }
        /// <summary>
        /// Text of the line, without its line break
        /// </summary>
        public string Text { get; }
    }

    /// <summary>
    /// Line based diff: common lines at both ends are skipped, then the longest common
    /// subsequence of the remaining lines gives the removed and added lines.
    /// </summary>
    public static class LineDiff
    {
        /// <summary>Above this many line pairs to compare, the diff is not computed (memory)</summary>
        public const long MaxComparedLinePairs = 4000000;

        /// <summary>Returns the diff, or null when the texts are too large and too different to compare</summary>
        public static List<DiffLine> Compute(string oldText, string newText)
        {
            var oldLines = SplitLines(oldText);
            var newLines = SplitLines(newText);

            var prefix = 0;
            while (prefix < oldLines.Length && prefix < newLines.Length && oldLines[prefix] == newLines[prefix]) prefix++;

            var suffix = 0;
            while (suffix < oldLines.Length - prefix && suffix < newLines.Length - prefix
                   && oldLines[oldLines.Length - 1 - suffix] == newLines[newLines.Length - 1 - suffix]) suffix++;

            var n = oldLines.Length - prefix - suffix;
            var m = newLines.Length - prefix - suffix;
            if ((long)n * m > MaxComparedLinePairs) return null;

            var result = new List<DiffLine>();
            for (var i = 0; i < prefix; i++)
            {
                result.Add(new DiffLine(DiffKind.Same, oldLines[i], i + 1, i + 1));
            }

            // lcs[i, j] = length of the longest common subsequence of old[i..] and new[j..]
            var lcs = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
            {
                for (var j = m - 1; j >= 0; j--)
                {
                    lcs[i, j] = oldLines[prefix + i] == newLines[prefix + j]
                        ? lcs[i + 1, j + 1] + 1
                        : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
                }
            }

            int oi = 0, ni = 0;
            while (oi < n || ni < m)
            {
                if (oi < n && ni < m && oldLines[prefix + oi] == newLines[prefix + ni])
                {
                    result.Add(new DiffLine(DiffKind.Same, oldLines[prefix + oi], prefix + oi + 1, prefix + ni + 1));
                    oi++;
                    ni++;
                }
                else if (oi < n && (ni == m || lcs[oi + 1, ni] >= lcs[oi, ni + 1]))
                {
                    result.Add(new DiffLine(DiffKind.Removed, oldLines[prefix + oi], prefix + oi + 1));
                    oi++;
                }
                else
                {
                    result.Add(new DiffLine(DiffKind.Added, newLines[prefix + ni], 0, prefix + ni + 1));
                    ni++;
                }
            }

            for (var i = 0; i < suffix; i++)
            {
                var o = oldLines.Length - suffix + i;
                var w = newLines.Length - suffix + i;
                result.Add(new DiffLine(DiffKind.Same, oldLines[o], o + 1, w + 1));
            }

            return result;
        }

        /// <summary>Keeps changed lines and the given number of unchanged lines around them</summary>
        public static List<DiffLine> WithContext(List<DiffLine> diff, int context = 3)
        {
            var keep = new bool[diff.Count];
            for (var i = 0; i < diff.Count; i++)
            {
                if (diff[i].Kind == DiffKind.Same) continue;

                for (var j = Math.Max(0, i - context); j <= Math.Min(diff.Count - 1, i + context); j++)
                {
                    keep[j] = true;
                }
            }

            var result = new List<DiffLine>();
            var skipped = 0;
            for (var i = 0; i < diff.Count; i++)
            {
                if (keep[i])
                {
                    if (skipped > 0)
                    {
                        result.Add(new DiffLine(DiffKind.Skipped, $"... {skipped} unchanged line(s) ..."));
                        skipped = 0;
                    }
                    result.Add(diff[i]);
                }
                else
                {
                    skipped++;
                }
            }

            if (skipped > 0 && result.Count > 0)
            {
                result.Add(new DiffLine(DiffKind.Skipped, $"... {skipped} unchanged line(s) ..."));
            }

            return result;
        }

        /// <summary>
        /// Splits on \r\n, \n or \r, so that line endings alone don't show as changes
        /// </summary>
        private static string[] SplitLines(string text)
        {
            if (string.IsNullOrEmpty(text)) return new string[0];

            return Regex.Split(text.TrimEnd('\r', '\n'), "\r\n|\r|\n");
        }
    }
}
