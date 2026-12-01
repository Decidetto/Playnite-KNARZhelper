using System;
using System.Collections.Concurrent;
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
        /// Downloads all screenshots in the group.
        /// </summary>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="cancellationToken">Token that stops the downloads.</param>
        /// <returns>True if new screenshots were downloaded.</returns>
        public async Task<bool> DownloadAsync(int thumbNailHeight, CancellationToken cancellationToken = default)
        {
            try
            {
                var bag = new ConcurrentBag<bool>();
                var maxParallel = 4;
                var throttler = new SemaphoreSlim(initialCount: maxParallel);
                var tasks = Screenshots.Select(async screenshot =>
                {
                    await throttler.WaitAsync(cancellationToken);
                    try
                    {
                        var response = await screenshot.DownloadAsync(BasePath, cancellationToken);
                        response |= await screenshot.GenerateThumbnailAsync(thumbNailHeight);
                        bag.Add(response);
                    }
                    finally
                    {
                        throttler.Release();
                    }
                });
                await Task.WhenAll(tasks);

                if (bag.Count > 0)
                {
                    Save();
                }

                return bag.Any(x => x);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex);

                return false;
            }
        }

        /// <summary>
        /// Opens the path to the json file in windows explorer.
        /// </summary>
        public void OpenContainingFolder() => Process.Start("explorer.exe", BasePath);

        /// <summary>
        /// Creates thumbnails to all screenshots in the group and regenerates already existing ones.
        /// </summary>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="replaceExisting">Flag to replace existing thumbnails</param>
        /// <param name="alwaysCreateThumbnails">
        /// Flag to always create thumbnails, even if they already exist
        /// </param>
        /// <param name="cancellationToken">Token checked between screenshots.</param>
        /// <returns>True if new thumbnails were generated.</returns>
        public async Task<bool> RefreshThumbnailsAsync(int thumbNailHeight, bool replaceExisting = true, bool alwaysCreateThumbnails = false, CancellationToken cancellationToken = default)
        {
            var generated = false;

            try
            {
                foreach (var screenshot in Screenshots)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    generated |= await screenshot.GenerateThumbnailAsync(thumbNailHeight, replaceExisting, alwaysCreateThumbnails, BasePath);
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

            Save();

            return generated;
        }
    }
}
