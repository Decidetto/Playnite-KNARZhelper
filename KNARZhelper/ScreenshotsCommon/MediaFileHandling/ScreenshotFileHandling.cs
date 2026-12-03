using KNARZhelper.FilesCommon;
using KNARZhelper.MetadataCommon.Enum;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace KNARZhelper.ScreenshotsCommon.Models
{
    /// <summary>
    /// Media file functionality for the Screenshot class. Usually not needed by provider addons.
    /// </summary>
    public partial class Screenshot : ObservableObject
    {
        /// <summary>
        /// Specifies if the screenshot can be opened locally.
        /// </summary>
        [DontSerialize]
        public bool CanBeOpened => IsLocal;

        /// <summary>
        /// Specifies if the screenshot can be copied or set as game media: everything but web videos.
        /// </summary>
        [DontSerialize]
        public bool CanBeCopied => !PathIsUrl || VideoPath == null;

        /// <summary>
        /// Specifies whether the screenshot's origin is local.
        /// </summary>
        [DontSerialize]
        public bool IsLocal => File.Exists(Path);

        /// <summary>
        /// Determines if the screenshot is a local video (PromoVideo or PrivateVideo). Web videos
        /// return false, since the MediaElement can't play those and crashes Playnite in the process.
        /// </summary>
        [DontSerialize]
        public bool IsVideo => VideoPath != null && IsLocal;

        /// <summary>
        /// Copies the screenshot image to the clipboard.
        /// </summary>
        public void CopyToClipboard()
        {
            if (!CanBeOpened)
            {
                return;
            }

            var fileInfo = new FileInfo(DisplayPath);

            if (fileInfo.Exists)
            {
                try
                {
                    Clipboard.SetImage(BitmapFrame.Create(new Uri(DisplayPath, UriKind.Absolute)));
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to copy screenshot to clipboard: {ex}");
                }
            }
        }

        /// <summary>
        /// Caches the thumbnail of a web screenshot as <c>{Id}_thumb{ext}</c> in the folder. A
        /// distinct provider thumbnail is saved as delivered; otherwise the full image is fetched
        /// once and shrunk. Videos only use a distinct thumbnail. An existing thumbnail is adopted
        /// without a request. An unusable <see cref="DownloadedThumbnailPath"/> is dropped (see
        /// <see cref="IsUsableThumbnail"/>). Delivered bytes that aren't a complete image are a
        /// failure. On failure it otherwise stays as it was.
        /// </summary>
        /// <param name="folder">Folder of the thumbnail, usually the group's base path.</param>
        /// <param name="height">Height of shrunk thumbnails.</param>
        /// <param name="replaceExisting">Fetch again even if a thumbnail exists.</param>
        /// <param name="downloader">Downloader used for the requests.</param>
        /// <param name="cancellationToken">Token that aborts the fetch and the write.</param>
        /// <returns>True if <see cref="DownloadedThumbnailPath"/> changed.</returns>
        public async Task<bool> CacheThumbnailAsync(string folder, int height, bool replaceExisting, FileDownloader downloader, CancellationToken cancellationToken)
        {
            if (!PathIsUrl)
            {
                return false;
            }

            var dropped = DropUnusableThumbnail(folder);

            try
            {
                if (!replaceExisting)
                {
                    if (!string.IsNullOrEmpty(DownloadedThumbnailPath))
                    {
                        return false;
                    }

                    var existing = Directory.Exists(folder)
                        ? Directory.GetFiles(folder, $"{Id}_thumb*").FirstOrDefault(f => IsUsableThumbnail(f, folder))
                        : null;

                    if (existing != null)
                    {
                        DownloadedThumbnailPath = existing;
                        return true;
                    }
                }

                // Any difference but the #fragment makes the thumbnail distinct, the query included.
                var hasDistinctThumbnail = ThumbnailPath.IsValidHttpUrl()
                    && !string.Equals(new Uri(ThumbnailPath).GetLeftPart(UriPartial.Query), new Uri(Path).GetLeftPart(UriPartial.Query), StringComparison.OrdinalIgnoreCase);

                if (!hasDistinctThumbnail
                    && (VideoPath != null
                        || !ImageHelper.SupportedImageExtensions.Contains(FileHelper.GetFileExtensionFromUrl(Path).ToLowerInvariant())))
                {
                    return dropped;
                }

                var extension = hasDistinctThumbnail ? FileHelper.GetFileExtensionFromUrl(ThumbnailPath).ToLowerInvariant() : ".jpg";
                extension = ImageHelper.SupportedImageExtensions.Contains(extension) ? extension : ".jpg";

                var bytes = await downloader.DownloadFileAsync(new Uri(hasDistinctThumbnail ? ThumbnailPath : Path), cancellationToken);

                // Anything but a complete image (an HTML error page, a cut-off body) is a failed fetch, retried on the next load.
                MediaHelper.EnsureDecodable(bytes);

                if (!hasDistinctThumbnail)
                {
                    bytes = MediaHelper.ScaleToJpeg(bytes, height);
                }

                var thumbnailPath = System.IO.Path.Combine(folder, $"{Id}_thumb{extension}");
                FileHelper.WriteAllBytesAtomic(thumbnailPath, bytes, cancellationToken);
                DownloadedThumbnailPath = thumbnailPath;

                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.Error(exception, $"Error trying to cache thumbnail for {Path}");
                return dropped;
            }
        }

        /// <summary>
        /// Clears <see cref="DownloadedThumbnailPath"/> if it isn't a usable thumbnail, so only
        /// this screenshot's thumbnails in the plugin's own folder are used.
        /// </summary>
        /// <returns>True if it was cleared.</returns>
        private bool DropUnusableThumbnail(string folder)
        {
            if (string.IsNullOrEmpty(DownloadedThumbnailPath) || IsUsableThumbnail(DownloadedThumbnailPath, folder))
            {
                return false;
            }

            DownloadedThumbnailPath = null;
            return true;
        }

        /// <summary>
        /// A usable thumbnail is a non-empty <c>{Id}_thumb*</c> file inside the folder that isn't
        /// a temporary file. Anything else counts as missing.
        /// </summary>
        private bool IsUsableThumbnail(string path, string folder)
        {
            try
            {
                var root = System.IO.Path.GetFullPath(folder).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
                var file = new FileInfo(path);

                return file.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    && file.Name.StartsWith($"{Id}_thumb", StringComparison.OrdinalIgnoreCase)
                    && !file.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase)
                    && file.Exists
                    && file.Length > 0;
            }
            catch (Exception)
            {
                // An invalid path counts as unusable.
                return false;
            }
        }

        /// <summary>
        /// Builds <c>{Id}_thumb.jpg</c> in the folder from a local screenshot's file, which is only
        /// read. A thumbnail outside the folder is not used. Web screenshots use <see cref="CacheThumbnailAsync"/>.
        /// </summary>
        /// <param name="folder">Folder of the thumbnail, usually the group's base path.</param>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="replaceExisting">When true existing thumbnails will be regenerated</param>
        /// <param name="cancellationToken">Token that aborts the thumbnail write.</param>
        /// <returns>True if <see cref="DownloadedThumbnailPath"/> changed or the thumbnail was rebuilt.</returns>
        public async Task<bool> GenerateThumbnailAsync(string folder, int thumbNailHeight, bool replaceExisting, CancellationToken cancellationToken = default)
        {
            if (PathIsUrl || string.IsNullOrEmpty(folder))
            {
                return false;
            }

            var dropped = DropUnusableThumbnail(folder);

            if (!replaceExisting && !string.IsNullOrEmpty(DownloadedThumbnailPath))
            {
                return false;
            }

            var fileExtension = FileHelper.GetFileExtensionFromUrl(Path).ToLowerInvariant();

            // We only support a few extensions out of the box to avoid errors with unusual file types.
            if (!ImageHelper.SupportedImageExtensions.Contains(fileExtension) && !VideoHelper.SupportedVideoExtensions.Contains(fileExtension))
            {
                return dropped;
            }

            if (!File.Exists(Path))
            {
                Log.Info($"Local screenshot {Path} not found, no thumbnail generated.");
                return dropped;
            }

            try
            {
                var thumbnailPath = System.IO.Path.Combine(folder, $"{Id}_thumb.jpg");

                // The user's file is only read, even when it sits at its own thumbnail path.
                if (string.Equals(System.IO.Path.GetFullPath(Path), System.IO.Path.GetFullPath(thumbnailPath), StringComparison.OrdinalIgnoreCase))
                {
                    return dropped;
                }

                var thumb = await MediaHelper.CreateThumbnailImage(Path, thumbNailHeight, thumbnailPath, cancellationToken);
                var changed = thumb != null || DownloadedThumbnailPath != null;
                DownloadedThumbnailPath = thumb?.FullName;
                return dropped || changed;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.Error(exception, $"Error trying to generate thumbnail for {Path}");
                return dropped;
            }
        }

        /// <summary>
        /// Opens the folder containing the screenshot in File Explorer.
        /// </summary>
        public void OpenContainingFolder()
        {
            if (!CanBeOpened)
            {
                return;
            }

            if (new FileInfo(DisplayPath).Directory.Exists)
            {
                Process.Start("explorer.exe", $"/select, \"{DisplayPath}\"");

                return;
            }
        }

        /// <summary>
        /// Opens the screenshot in its associated application.
        /// </summary>
        public void OpenInAssociatedApplication()
        {
            if (!CanBeOpened)
            {
                return;
            }

            var fileInfo = new FileInfo(DisplayPath);

            if (fileInfo.Exists)
            {
                Process.Start(new ProcessStartInfo(fileInfo.FullName) { UseShellExecute = true });
            }
        }

        /// <summary>
        /// Opens the screenshot URL in the default web browser.
        /// </summary>
        public void OpenInBrowser()
        {
            if (PathIsUrl)
            {
                Process.Start(new ProcessStartInfo(Path));
            }
        }

        /// <param name="file">Local copy of a web screenshot to use instead of <see cref="DisplayPath"/>.</param>
        public void SetAs(Game game, FieldType mediaType = FieldType.Background, string file = null)
        {
            if (file == null && !CanBeOpened)
            {
                return;
            }

            var source = file ?? DisplayPath;

            API.Instance.MainView.UIDispatcher.Invoke(delegate
            {
                string ReplaceImage(string oldImage)
                {
                    var image = API.Instance.Database.AddFile(source, game.Id);
                    API.Instance.Database.RemoveFile(oldImage);
                    return image;
                }

                switch (mediaType)
                {
                    case FieldType.Background:
                        game.BackgroundImage = ReplaceImage(game.BackgroundImage);
                        break;

                    case FieldType.Cover:
                        game.CoverImage = ReplaceImage(game.CoverImage);
                        break;

                    case FieldType.Icon:
                        game.Icon = ReplaceImage(game.Icon);
                        break;

                    case FieldType.Logo:
                        AddonInteractions.SetImageAsLogo(game, source);
                        break;

                    default:
                        throw new NotSupportedException($"Media type {mediaType} is not supported.");
                }

                API.Instance.Database.Games.Update(game);
            });
        }
    }
}
