using KNARZhelper.FilesCommon;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KNARZhelper.ScreenshotsCommon.Models
{
    /// <summary>
    /// Media file functionality for the ScreenshotGroups class. Usually not needed by provider addons.
    /// </summary>
    public partial class ScreenshotGroups : ObservableCollection<ScreenshotGroup>
    {
        /// <summary>
        /// Per group: caches the missing thumbnails of the web screenshots, clears the legacy
        /// downloaded paths and saves the group once if anything changed. A failing group is logged
        /// and the others continue.
        /// </summary>
        /// <param name="thumbNailHeight">Height of shrunk thumbnails.</param>
        /// <param name="downloader">Downloader used for the requests.</param>
        /// <param name="cancellationToken">Token that stops the fetches and the saves.</param>
        /// <returns>True if any group changed.</returns>
        public async Task<bool> CacheThumbnailsAsync(int thumbNailHeight, FileDownloader downloader, CancellationToken cancellationToken)
        {
            var changed = false;

            foreach (var group in this)
            {
                try
                {
                    var groupChanged = await group.CacheThumbnailsAsync(thumbNailHeight, false, downloader, cancellationToken);
                    groupChanged |= group.ClearLegacyDownloads();

                    if (groupChanged)
                    {
                        changed = true;
                        group.Save(cancellationToken);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // One failing group must not stop the others.
                    Log.Error(ex, $"Error caching thumbnails for {group.FileName}");
                }
            }

            return changed;
        }

        /// <summary>
        /// Refreshes all thumbnails in all groups: web thumbnails are fetched again, local ones
        /// regenerated. A group is saved only if it changed. A failing group is logged and the
        /// others continue.
        /// </summary>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="providerId">Provider GUID to filter which groups to refresh, or default for all.</param>
        /// <param name="downloader">Downloader used for the web thumbnails.</param>
        /// <param name="cancellationToken">Token that stops the refresh.</param>
        /// <returns>True if new thumbnails were generated.</returns>
        public async Task<bool> RefreshAllThumbnailsAsync(int thumbNailHeight, Guid providerId, FileDownloader downloader, CancellationToken cancellationToken)
        {
            var generated = false;

            foreach (var group in this.Where(g => providerId == default || g.Provider.Id.Equals(providerId)))
            {
                try
                {
                    var groupChanged = await group.CacheThumbnailsAsync(thumbNailHeight, true, downloader, cancellationToken);
                    groupChanged |= await group.RefreshThumbnailsAsync(thumbNailHeight, true, cancellationToken);

                    if (groupChanged)
                    {
                        generated = true;
                        group.Save(cancellationToken);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // One failing group must not stop the others.
                    Log.Error(ex, $"Error refreshing thumbnails for {group.FileName}");
                }
            }

            return generated;
        }
    }
}
