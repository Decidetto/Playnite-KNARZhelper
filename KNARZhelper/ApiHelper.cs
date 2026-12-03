using Newtonsoft.Json;
using System;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KNARZhelper
{
    internal static class ApiHelper
    {
        /// <summary>
        /// Gets a JSON result from an API and deserializes it.
        /// </summary>
        /// <typeparam name="T">Type the JSON gets deserialized to</typeparam>
        /// <param name="apiUrl">Url to fetch the JSON result from</param>
        /// <param name="apiName">API name for the error message</param>
        /// <param name="encoding">the encoding to use</param>
        /// <param name="body">the body to send to the api</param>
        /// <returns>Deserialized JSON result</returns>
        internal static T GetJsonFromApi<T>(string apiUrl, string apiName, Encoding encoding = null, string body = "")
        {
            try
            {
                return AsyncHelper.RunSync(async () => await GetJsonFromApiAsync<T>(apiUrl, apiName, encoding, body));
            }
            catch (Exception ex)
            {
                Log.Error(ex, $"Error loading data from {apiName} - {apiUrl}");
            }

            return default;
        }

        /// <summary>
        /// Gets a JSON result from an API and deserializes it.
        /// </summary>
        /// <typeparam name="T">Type the JSON gets deserialized to</typeparam>
        /// <param name="apiUrl">Url to fetch the JSON result from</param>
        /// <param name="apiName">API name for the error message</param>
        /// <param name="encoding">the encoding to use</param>
        /// <param name="body">the body to send to the api</param>
        /// <param name="cancellationToken">Token that aborts the request.</param>
        /// <returns>Deserialized JSON result</returns>
        internal static async Task<T> GetJsonFromApiAsync<T>(string apiUrl, string apiName, Encoding encoding = null, string body = "", CancellationToken cancellationToken = default)
        {
            try
            {
                var pageSource = string.Empty;

                if (encoding is null)
                {
                    encoding = Encoding.Default;
                }

                var client = new WebClient { Encoding = encoding };

                client.Headers.Add("Accept", "application/json");
                client.Headers.Add("user-agent", "Playnite LinkUtilities AddOn");

                var uri = new Uri(apiUrl);

                var task = default(Task<string>);

                cancellationToken.ThrowIfCancellationRequested();

                using (cancellationToken.Register(client.CancelAsync))
                {
                    if (body.Length == 0)
                    {
                        task = client.DownloadStringTaskAsync(uri);
                    }
                    else
                    {
                        client.Headers.Add("Content-Type", "application/json");

                        task = client.UploadStringTaskAsync(uri, body);
                    }

                    if (await Task.WhenAny(task, Task.Delay(10000, cancellationToken)) != task)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        throw new Exception($"Timeout loading data from {apiName} - {apiUrl}");
                    }

                    pageSource = await task;
                }

                return JsonConvert.DeserializeObject<T>(pageSource);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (WebException ex) when (ex.Status == WebExceptionStatus.RequestCanceled && cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception ex)
            {
                Log.Error(ex, $"Error loading data from {apiName} - {apiUrl}");
            }

            return default;
        }
    }
}
