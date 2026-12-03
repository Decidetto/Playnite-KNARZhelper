using Playnite.SDK;
using Playnite.SDK.Data;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace KNARZhelper.ScreenshotsCommon.Models
{
    /// <summary>
    /// Collection of screenshot groups.
    /// </summary>
    public partial class ScreenshotGroups : ObservableCollection<ScreenshotGroup>
    {
        private string _basePath;
        private Guid _gameId;

        /// <summary>
        /// Creates a new instance of the ScreenshotGroups class.
        /// </summary>
        public ScreenshotGroups()
        {
        }

        /// <summary>
        /// Creates a new instance of the ScreenshotGroups class and populates it from JSON files.
        /// </summary>
        /// <param name="basePath">
        /// Base path where the JSON files are located. This is the add-on data path containing
        /// folders for each game.
        /// </param>
        /// <param name="gameId">
        /// Unique identifier for the game. This is the name of the sub folder in the base path
        /// </param>
        public ScreenshotGroups(string basePath, Guid gameId)
        {
            _gameId = gameId;
            CreateGroupsFromFiles(basePath, gameId);
        }

        /// <summary>
        /// True if there is more than one screenshot group in the collection. Can be used to
        /// differentiate singular and plural.
        /// </summary>
        [DontSerialize]
        public bool HasMoreThanOneGroup => Count > 1;

        [DontSerialize]
        public bool HasScreenshots => ScreenshotCount > 0;

        /// <summary>
        /// Number of screenshots in all groups
        /// </summary>
        [DontSerialize]
        public int ScreenshotCount => Count == 0 ? 0 : this.Sum(g => g.Screenshots.Count);

        /// <summary>
        /// Creates screenshot groups from JSON files located in the specified base path and game ID.
        /// </summary>
        /// <param name="basePath">
        /// Base path where the JSON files are located. This is the add-on data path containing
        /// folders for each game.
        /// </param>
        /// <param name="gameId">
        /// Unique identifier for the game. This is the name of the sub folder in the base path
        /// </param>
        /// <param name="createEmptyGroupOnError"></param>
        /// <param name="load">Loads a group from a file; defaults to <see cref="ScreenshotGroup.CreateFromFile"/>.</param>
        public void CreateGroupsFromFiles(string basePath, Guid gameId, bool createEmptyGroupOnError = true, Func<FileInfo, ScreenshotGroup> load = null)
        {
            load = load ?? ScreenshotGroup.CreateFromFile;

            _basePath = basePath;
            _gameId = gameId;

            if (gameId == Guid.Empty)
            {
                if (createEmptyGroupOnError)
                {
                    Add(new ScreenshotGroup(ResourceProvider.GetString("LOCScreenshotUtilitiesMessageNoGameSelected")));
                }

                return;
            }

            var path = ScreenshotHelper.GetDownloadPath(basePath, gameId, createDir: false);

            if (!path.Exists)
            {
                if (createEmptyGroupOnError)
                {
                    Add(new ScreenshotGroup(ResourceProvider.GetString("LOCScreenshotUtilitiesMessageNoScreenshotsFound")));
                }

                return;
            }

            var files = EnumerateFilesWithoutReparsePoints(path, "*.json");

            if (!files.Any())
            {
                if (createEmptyGroupOnError)
                {
                    Add(new ScreenshotGroup(ResourceProvider.GetString("LOCScreenshotUtilitiesMessageNoScreenshotsFound")));
                }

                return;
            }

            foreach (var file in files)
            {
                try
                {
                    var group = load(file);

                    // Callers sort and match groups by provider, so one file without it would hide the others.
                    if (group != null && string.IsNullOrWhiteSpace(group.Provider?.Name))
                    {
                        throw new InvalidDataException("The group has no provider name.");
                    }

                    if (group?.Screenshots?.Count > 0)
                    {
                        Add(group);
                        continue;
                    }
                }
                catch (Exception ex)
                {
                    Log.Error(ex, $"Failed to load screenshots from file {file.FullName}");
                }
            }
        }

        /// <summary>
        /// Deletes every file in the game folder of the base path captured by
        /// <see cref="CreateGroupsFromFiles"/> that is neither a JSON file nor a cached thumbnail.
        /// Only that folder is enumerated and reparse points (junctions, symlinks) are never
        /// followed, so paths from the JSON never cause a delete elsewhere. A file that can't be
        /// deleted is logged and skipped.
        /// </summary>
        /// <returns>True if any file was deleted.</returns>
        public bool DeleteOrphanedFiles()
        {
            if (_gameId == Guid.Empty || string.IsNullOrEmpty(_basePath))
            {
                return false;
            }

            try
            {
                var directoryInfo = ScreenshotHelper.GetDownloadPath(_basePath, _gameId, createDir: false);

                if (directoryInfo is null || !directoryInfo.Exists)
                {
                    return false;
                }

                var root = directoryInfo.FullName.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

                var filesToKeep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var thumbnailPath in this.SelectMany(g => g.Screenshots)
                    .Select(s => s.DownloadedThumbnailPath)
                    .Where(p => !string.IsNullOrEmpty(p)))
                {
                    try
                    {
                        filesToKeep.Add(Path.GetFullPath(thumbnailPath));
                    }
                    catch (Exception ex)
                    {
                        // A malformed path names no file, so it keeps nothing; the rest of the cleanup still runs.
                        Log.Error(ex, $"Invalid thumbnail path {thumbnailPath}");
                    }
                }

                var orphans = EnumerateFilesWithoutReparsePoints(directoryInfo, "*")
                    .Where(f => !f.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                        && !filesToKeep.Contains(f.FullName)
                        && f.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var deleted = false;

                foreach (var orphan in orphans)
                {
                    try
                    {
                        orphan.Delete();
                        deleted = true;
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, $"Failed to delete {orphan.FullName}");
                    }
                }

                return deleted;
            }
            catch (Exception ex)
            {
                Log.Error(ex);

                return false;
            }
        }

        /// <summary>
        /// Checks the saved JSON files of a game, including its provider subfolders, without
        /// creating the game folder or following reparse points. Doesn't log: the job that loads
        /// the same files logs their errors.
        /// </summary>
        /// <param name="basePath">Add-on data path containing a folder for each game.</param>
        /// <param name="gameId">Unique identifier for the game.</param>
        /// <param name="load">Loads a group from a file; defaults to <see cref="ScreenshotGroup.CreateFromFile"/>.</param>
        /// <returns>
        /// True only if there is at least one JSON file and every one loads as a group without
        /// screenshots. No saved data or a file that fails to load gives false.
        /// </returns>
        public static bool SavedListsNoScreenshots(string basePath, Guid gameId, Func<FileInfo, ScreenshotGroup> load = null)
        {
            // An empty base path would make GetDownloadPath ask the Playnite API and log on failure.
            if (string.IsNullOrEmpty(basePath) || gameId == Guid.Empty)
            {
                return false;
            }

            load = load ?? ScreenshotGroup.CreateFromFile;

            try
            {
                var path = ScreenshotHelper.GetDownloadPath(basePath, gameId, createDir: false);

                // A game folder that is a reparse point counts as unknown, like the ones below it.
                if (path is null || !path.Exists || (path.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return false;
                }

                var anyFile = false;

                foreach (var file in EnumerateFilesWithoutReparsePoints(path, "*.json"))
                {
                    var group = load(file);

                    if (group?.Screenshots is null || group.Screenshots.Count > 0)
                    {
                        return false;
                    }

                    anyFile = true;
                }

                return anyFile;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Enumerates the files of the directory and its subdirectories without descending into
        /// reparse points, which could lead outside the directory.
        /// </summary>
        private static IEnumerable<FileInfo> EnumerateFilesWithoutReparsePoints(DirectoryInfo directory, string searchPattern)
            => directory.EnumerateFiles(searchPattern)
                .Concat(directory.EnumerateDirectories()
                    .Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0)
                    .SelectMany(d => EnumerateFilesWithoutReparsePoints(d, searchPattern)));

        /// <summary>
        /// Groups of the provider, or all groups for default. A group without a provider (like the
        /// message groups of <see cref="CreateGroupsFromFiles"/>) belongs to no provider.
        /// </summary>
        public IEnumerable<ScreenshotGroup> GroupsOfProvider(Guid providerId)
            => this.Where(g => providerId == default || g.Provider?.Id == providerId);

        /// <summary>
        /// Resets the collection by clearing all groups.
        /// </summary>
        public void Reset() => Clear();
    }
}
