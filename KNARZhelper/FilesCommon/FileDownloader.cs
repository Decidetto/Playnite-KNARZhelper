using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace KNARZhelper.FilesCommon
{
    /// <summary>
    /// A utility class for downloading files asynchronously using HttpClient.
    /// </summary>
    public class FileDownloader : IDisposable
    {
        private static FileDownloader _instance;
        private bool _disposed;
        private HttpClient _httpClient;

        /// <summary>
        /// Initializes a new instance of the <see cref="FileDownloader"/> class.
        /// </summary>
        /// <param name="httpClient">An optional HttpClient instance to use for downloading files.</param>
        public FileDownloader(HttpClient httpClient = null)
        {
            InitHttpClient(httpClient);
        }

        /// <summary>
        /// Gets the singleton instance of the <see cref="FileDownloader"/> class.
        /// </summary>
        /// <returns>The singleton instance of the <see cref="FileDownloader"/> class.</returns>
        public static FileDownloader Instance() => _instance ?? (_instance = new FileDownloader());

        /// <summary>
        /// Disposes the HttpClient instance used by the FileDownloader.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _httpClient.Dispose();
            GC.SuppressFinalize(this);
            _disposed = true;
        }

        /// <summary>
        /// Downloads a file asynchronously from the <paramref name="uri"/> and places it in the
        /// specified <paramref name="directoryPath"/> with the specified <paramref name="fileName"/>.
        /// </summary>
        /// <param name="directoryPath">
        /// The relative or absolute path to the directory including the filename to be used.
        /// </param>
        /// <param name="uri">The URI for the file to download.</param>
        /// <param name="cancellationToken">Token that aborts the request.</param>
        /// <returns>FileInfo of the downloaded file</returns>
        public async Task<FileInfo> DownloadFileAsync(string directoryPath, Uri uri, CancellationToken cancellationToken = default)
        {
            File.WriteAllBytes(directoryPath, await DownloadFileAsync(uri, cancellationToken));

            return new FileInfo(directoryPath);
        }

        /// <summary>
        /// Downloads a file asynchronously from the <paramref name="uri"/> and returns it as a byte array.
        /// </summary>
        /// <param name="uri">The URI for the file to download.</param>
        /// <param name="cancellationToken">Token that aborts the request.</param>
        /// <returns>Byte array of the downloaded file</returns>
        public async Task<byte[]> DownloadFileAsync(Uri uri, CancellationToken cancellationToken = default)
        {
            if (_disposed)
            {
                InitHttpClient();
            }

            using (var response = await _httpClient.GetAsync(uri, cancellationToken))
            {
                response.EnsureSuccessStatusCode();

                return await response.Content.ReadAsByteArrayAsync();
            }
        }

        /// <summary>
        /// Streams the file at <paramref name="uri"/> to <paramref name="path"/> without holding it
        /// in memory. A failed or cancelled download leaves no file at <paramref name="path"/>.
        /// </summary>
        /// <param name="uri">The URI for the file to download.</param>
        /// <param name="path">The file to write; an existing file is overwritten.</param>
        /// <param name="cancellationToken">Token that aborts the request and the copy.</param>
        public async Task DownloadToFileAsync(Uri uri, string path, CancellationToken cancellationToken = default)
        {
            if (_disposed)
            {
                InitHttpClient();
            }

            try
            {
                using (var response = await _httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                {
                    response.EnsureSuccessStatusCode();

                    using (var source = await response.Content.ReadAsStreamAsync())
                    using (var target = File.Create(path))
                    {
                        await source.CopyToAsync(target, 81920, cancellationToken);
                    }
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception ex)
                {
                    // The download's own exception is the one that matters.
                    Log.Error(ex, $"Error deleting partial download {path}");
                }

                throw;
            }
        }

        private void InitHttpClient(HttpClient httpClient = null)
        {
            _httpClient = httpClient ?? new HttpClient();

            _httpClient.Timeout = TimeSpan.FromSeconds(60);
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/58.0.3029.110 Safari/537.3");
        }
    }
}
