using ImageMagick;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace KNARZhelper.FilesCommon
{
    public class MediaHelper
    {
        /// <summary>
        /// Creates a thumbnail image.
        /// </summary>
        /// <param name="imageFileName">The path to the original image file.</param>
        /// <param name="thumbNailHeight">Height of the thumbnails that will be generated</param>
        /// <param name="thumbnailFileName">The path to the thumbnail image file.</param>
        /// <param name="cancellationToken">Token that aborts the download and the write.</param>
        /// <returns>The FileInfo of the created thumbnail image.</returns>
        public static async Task<FileInfo> CreateThumbnailImage(string imageFileName, int thumbNailHeight, string thumbnailFileName = "", CancellationToken cancellationToken = default)
        {
            byte[] imageBytes = null;
            var videoInitialized = false;
            var extension = FileHelper.GetFileExtensionFromUrl(imageFileName).ToLowerInvariant();

            cancellationToken.ThrowIfCancellationRequested();

            if (ImageHelper.SupportedImageExtensions.Contains(extension))
            {
                imageBytes = imageFileName.IsValidHttpUrl()
                    ? await FileDownloader.Instance().DownloadFileAsync(new Uri(imageFileName), cancellationToken)
                    : File.ReadAllBytes(imageFileName);
            }

            if (string.IsNullOrEmpty(thumbnailFileName))
            {
                var fileInfo = new FileInfo(imageFileName);
                thumbnailFileName = Path.Combine(fileInfo.DirectoryName, $"{Path.GetFileNameWithoutExtension(fileInfo.Name)}_thumb.jpg");
            }

            // ffmpeg writes the raw frame to a temp file (swept by the cleanup), so the target is only written atomically.
            var frameFileInfo = new FileInfo($"{thumbnailFileName}.{Guid.NewGuid():N}.tmp");

            try
            {
                if (VideoHelper.SupportedVideoExtensions.Contains(extension))
                {
                    try
                    {
                        var ffMpeg = new NReco.VideoConverter.FFMpegConverter();

                        ffMpeg.GetVideoThumbnail(imageFileName, frameFileInfo.FullName, 5);

                        Task.Delay(TimeSpan.FromMilliseconds(100));

                        videoInitialized = true;

                        frameFileInfo.Refresh();

                        if (!frameFileInfo.Exists)
                        {
                            return null;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, $"Error processing video {imageFileName}");
                    }
                }

                if (!videoInitialized && imageBytes is null)
                {
                    return null;
                }

                try
                {
                    var thumbnailBytes = ScaleToJpeg(videoInitialized ? File.ReadAllBytes(frameFileInfo.FullName) : imageBytes, thumbNailHeight);
                    FileHelper.WriteAllBytesAtomic(thumbnailFileName, thumbnailBytes, cancellationToken);

                    return new FileInfo(thumbnailFileName);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Error(ex, $"Error processing image file {imageFileName}");
                }

                return null;
            }
            finally
            {
                try
                {
                    frameFileInfo.Refresh();

                    if (frameFileInfo.Exists)
                    {
                        frameFileInfo.Delete();
                    }
                }
                catch (Exception ex)
                {
                    // Logged, not thrown: a leftover temp file is swept by the cleanup.
                    Log.Error(ex, $"Failed to delete {frameFileInfo.FullName}");
                }
            }
        }

        /// <summary>
        /// Throws unless the bytes decode as a complete image. ImageMagick only warns about a
        /// truncated image, so a warning counts as a failure too. The bytes must also decode with
        /// the WPF decoder the viewer uses.
        /// </summary>
        /// <param name="bytes">The encoded image.</param>
        /// <exception cref="InvalidDataException">The bytes are empty or not a complete image.</exception>
        public static void EnsureDecodable(byte[] bytes)
        {
            if (bytes.Length == 0)
            {
                throw new InvalidDataException("The image is empty.");
            }

            string warning = null;

            try
            {
                using (var image = new MagickImage())
                {
                    image.Warning += (sender, e) => warning = warning ?? e.Message;
                    image.Read(bytes);
                }
            }
            catch (MagickException ex)
            {
                throw new InvalidDataException("The image can't be decoded.", ex);
            }

            if (warning != null)
            {
                throw new InvalidDataException($"The image is incomplete: {warning}");
            }

            // The viewer renders with WPF (LocalFileImageConverter), which can't read every format ImageMagick can (e.g. SVG).
            try
            {
                using (var stream = new MemoryStream(bytes))
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = stream;
                    image.EndInit();
                }
            }
            catch (Exception ex) when (ex is NotSupportedException || ex is FileFormatException || ex is IOException || ex is ArgumentException)
            {
                throw new InvalidDataException("The image can't be decoded by the viewer.", ex);
            }
        }

        /// <summary>
        /// Scales an image to the given height, keeping the aspect ratio, and encodes it as JPEG.
        /// </summary>
        /// <param name="bytes">The encoded source image.</param>
        /// <param name="height">Height of the result in pixels.</param>
        /// <returns>The JPEG bytes.</returns>
        public static byte[] ScaleToJpeg(byte[] bytes, int height)
        {
            using (var image = new MagickImage(bytes))
            {
                image.Scale(0, (uint)height);

                return image.ToByteArray(MagickFormat.Jpg);
            }
        }
    }
}
