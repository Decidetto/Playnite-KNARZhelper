using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
        /// Downloads all screenshots in all groups.
        /// </summary>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="providerGuids">
        /// Optional set of provider GUIDs to filter which groups to download from.
        /// </param>
        /// <param name="cancellationToken">Token that stops the downloads.</param>
        /// <returns>True if new screenshots were downloaded.</returns>
        public async Task<bool> DownloadAllAsync(int thumbNailHeight, HashSet<Guid> providerGuids = null, CancellationToken cancellationToken = default)
        {
            var bag = new ConcurrentBag<bool>();
            var maxParallel = 2;
            var throttler = new SemaphoreSlim(initialCount: maxParallel);
            var tasks = this.Where(g => providerGuids == null || providerGuids.Contains(g.Provider.Id)).Select(async group =>
            {
                await throttler.WaitAsync(cancellationToken);
                try
                {
                    bag.Add(await group.DownloadAsync(thumbNailHeight, cancellationToken));
                }
                finally
                {
                    throttler.Release();
                }
            });
            await Task.WhenAll(tasks);

            return bag.Any(x => x);
        }

        /// <summary>
        /// Refreshes all screenshots in all groups.
        /// </summary>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="providerId">Optional provider GUID to filter which groups to refresh.</param>
        /// <param name="alwaysCreateThumbnails">
        /// Optional flag to always create thumbnails, even if the screenshots aren't downloaded.
        /// </param>
        /// <param name="cancellationToken">Token that stops the refresh.</param>
        /// <returns>True if new thumbnails were generated.</returns>
        public async Task<bool> RefreshAllThumbnailsAsync(int thumbNailHeight, Guid providerId = default, bool alwaysCreateThumbnails = false, CancellationToken cancellationToken = default)
        {
            var generated = false;

            foreach (var group in this.Where(g => providerId == default || g.Provider.Id.Equals(providerId)))
            {
                generated |= await group.RefreshThumbnailsAsync(thumbNailHeight, true, alwaysCreateThumbnails, cancellationToken);
            }

            return generated;
        }
    }
}
