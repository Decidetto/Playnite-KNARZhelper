using KNARZhelper.FilesCommon;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace KNARZhelper.ScreenshotsCommon.Models
{
    /// <summary>
    /// Media file functionality for the ScreenshotGroup class. Usually not needed by provider addons.
    /// </summary>
    public partial class ScreenshotGroup : ObservableObject
    {
        /// <summary>
        /// Caches the thumbnails of all web screenshots in the group, at most four at once. The
        /// caller saves the group.
        /// </summary>
        /// <param name="thumbNailHeight">Height of shrunk thumbnails.</param>
        /// <param name="replaceExisting">Fetch again even if a thumbnail exists.</param>
        /// <param name="downloader">Downloader used for the requests.</param>
        /// <param name="cancellationToken">Token that stops the fetches.</param>
        /// <returns>True if any thumbnail changed.</returns>
        public async Task<bool> CacheThumbnailsAsync(int thumbNailHeight, bool replaceExisting, FileDownloader downloader, CancellationToken cancellationToken)
        {
            using (var throttler = new SemaphoreSlim(4))
            {
                var results = await Task.WhenAll(Screenshots.Where(s => s.PathIsUrl).ToList().Select(async screenshot =>
                {
                    await throttler.WaitAsync(cancellationToken);
                    try
                    {
                        return await screenshot.CacheThumbnailAsync(BasePath, thumbNailHeight, replaceExisting, downloader, cancellationToken);
                    }
                    finally
                    {
                        throttler.Release();
                    }
                }));

                return results.Any(r => r);
            }
        }

        /// <summary>
        /// Clears the legacy <see cref="Screenshot.DownloadedPath"/> of all screenshots.
        /// </summary>
        /// <returns>True if any screenshot still had one.</returns>
        public bool ClearLegacyDownloads()
        {
            var legacy = Screenshots.Where(s => s.DownloadedPath != null).ToList();

            legacy.ForEach(s => s.DownloadedPath = null);

            return legacy.Count > 0;
        }

        /// <summary>
        /// Opens the path to the json file in windows explorer.
        /// </summary>
        public void OpenContainingFolder() => Process.Start("explorer.exe", BasePath);

        /// <summary>
        /// Builds the thumbnails of all local screenshots in the group into its base path. The
        /// caller saves the group.
        /// </summary>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="replaceExisting">Flag to replace existing thumbnails</param>
        /// <param name="cancellationToken">Token checked between screenshots and before each write.</param>
        /// <returns>True if any thumbnail changed.</returns>
        public async Task<bool> RefreshThumbnailsAsync(int thumbNailHeight, bool replaceExisting, CancellationToken cancellationToken)
        {
            var generated = false;

            try
            {
                foreach (var screenshot in Screenshots)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    generated |= await screenshot.GenerateThumbnailAsync(BasePath, thumbNailHeight, replaceExisting, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex);
            }

            return generated;
        }
    }
}
