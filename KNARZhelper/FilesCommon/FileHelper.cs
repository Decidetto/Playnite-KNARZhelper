using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace KNARZhelper.FilesCommon
{
    /// <summary>
    /// Helper class for file operations.
    /// </summary>
    public static class FileHelper
    {
        private const string longPathPrefix = @"\\?\";
        private const string longPathUncPrefix = @"\\?\UNC\";

        /// <summary>
        /// Deletes the specified file. If the file is read-only and includeReadonly is true, the
        /// read-only attribute will be removed before deletion.
        /// </summary>
        /// <param name="path">The path to the file to delete.</param>
        /// <param name="includeReadonly">Whether to remove the read-only attribute before deletion.</param>
        public static void DeleteFile(string path, bool includeReadonly = false)
        {
            path = FixPathLength(path);

            var fileInfo = new FileInfo(path);

            if (!fileInfo.Exists)
            {
                return;
            }

            if (includeReadonly)
            {
                if ((fileInfo.Attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                {
                    fileInfo.Attributes ^= FileAttributes.ReadOnly;
                }
            }

            fileInfo.Delete();
        }

        /// <summary>
        /// Empties a directory without deleting itself in the process.
        /// </summary>
        /// <param name="directory">Directory to empty</param>
        public static void Empty(this DirectoryInfo directory)
        {
            foreach (var file in directory.GetFiles())
            {
                file.Delete();
            }

            foreach (var subDirectory in directory.GetDirectories())
            {
                subDirectory.Delete(true);
            }
        }

        /// <summary>
        /// Fixes the path length by adding the appropriate prefix for long paths if necessary.
        /// </summary>
        /// <param name="path">The file path to fix.</param>
        /// <returns>The fixed file path.</returns>
        public static string FixPathLength(string path)
        {
            // Relative paths don't support long paths https://docs.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation?tabs=cmd
            return !IsFullPath(path)
                ? path
                : path.Length >= 258 && !path.StartsWith(longPathPrefix)
                ? path.StartsWith(@"\\") ? longPathUncPrefix + path.Substring(2) : longPathPrefix + path
                : path;
        }

        /// <summary>
        /// Gets the file extension from a URL.
        /// </summary>
        /// <param name="url">The URL to get the file extension from.</param>
        /// <returns>The file extension, or an empty string if the URL is invalid.</returns>
        public static string GetFileExtensionFromUrl(string url)
        {
            try
            {
                return string.IsNullOrEmpty(url) ? string.Empty : Path.GetExtension(url.StripUriParams());
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Failed to get file extension from URL.");
                return string.Empty;
            }
        }

        public static int GetFileSizeInBytes(string path)
        {
            if (path.IsNullOrEmpty())
            {
                return 0;
            }

            path = FixPathLength(path);
            var fileInfo = new FileInfo(path);
            return fileInfo.Exists ? (int)fileInfo.Length : 0;
        }

        /// <summary>
        /// Checks if the given path is a full path (absolute path).
        /// </summary>
        /// <param name="path">The file path to check.</param>
        /// <returns>True if the path is a full path; otherwise, false.</returns>
        public static bool IsFullPath(string path) => !string.IsNullOrWhiteSpace(path) && Regex.IsMatch(path, @"^([a-zA-Z]:\\|\\\\)");

        /// <summary>
        /// Renames the specified file to the new name provided. The file will be moved to the same
        /// directory with the new name.
        /// </summary>
        /// <param name="this">The file to rename.</param>
        /// <param name="newName">The new name for the file.</param>
        public static void Rename(this FileInfo @this, string newName)
        {
            var filePath = Path.Combine(@this.Directory.FullName, newName);

            @this.MoveTo(filePath);
        }

        /// <summary>
        /// Writes the bytes to a temporary file in the same folder and then replaces the target
        /// with it, so the target is never left half-written. A failure or cancellation before the
        /// commit leaves the old file untouched and deletes the temporary file.
        /// </summary>
        /// <param name="path">The file path to write to.</param>
        /// <param name="bytes">The content to write.</param>
        /// <param name="cancellationToken">Checked once more right before the commit.</param>
        public static void WriteAllBytesAtomic(string path, byte[] bytes, CancellationToken cancellationToken)
        {
            var tempPath = FixPathLength($"{path}.{Guid.NewGuid():N}.tmp");
            path = FixPathLength(path);

            PrepareSaveFile(path, false);

            try
            {
                File.WriteAllBytes(tempPath, bytes);

                cancellationToken.ThrowIfCancellationRequested();

                if (File.Exists(path))
                {
                    File.Replace(tempPath, path, null);
                }
                else
                {
                    File.Move(tempPath, path);
                }
            }
            finally
            {
                // After a successful commit the temp file no longer exists.
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch (Exception ex)
                {
                    // Logged, not thrown, so the exception that ended the write keeps propagating.
                    try
                    {
                        Log.Error(ex, $"Failed to delete {tempPath}");
                    }
                    catch
                    {
                        // The logger itself failed (e.g. no Playnite host); nothing left to report to.
                    }
                }
            }
        }

        /// <summary>
        /// Writes the specified content to a file at the given path. If the file already exists, it
        /// will be deleted before writing.
        /// </summary>
        /// <param name="path">The file path to write to.</param>
        /// <param name="content">The content to write to the file.</param>
        /// <param name="useUtf8">Whether to use UTF-8 encoding.</param>
        internal static void WriteStringToFile(string path, string content, bool useUtf8 = false)
        {
            path = FixPathLength(path);

            PrepareSaveFile(path);

            if (useUtf8)
            {
                File.WriteAllText(path, content, Encoding.UTF8);
            }
            else
            {
                File.WriteAllText(path, content);
            }
        }

        private static void PrepareSaveFile(string path, bool deleteFile = true)
        {
            new DirectoryInfo(Path.GetDirectoryName(path)).Create();

            if (deleteFile)
            {
                DeleteFile(path, true);
            }
        }
    }
}
