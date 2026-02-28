using Newtonsoft.Json;
using Payloader.Models;
using System.Diagnostics;
using System.Net.Http;
using System.Text;

namespace Payloader.Services
{
    public class PayloadSender
    {
        private CancellationTokenSource? _cts;

        public event Action<TestResult>? OnRequestCompleted;
        public event Action<int, int>? OnProgressChanged;
        public event Action<TestSummary>? OnTestCompleted;

        public void Cancel()
        {
            _cts?.Cancel();
        }

        /// <summary>
        /// Send multiple requests with the given config and pre-built JSON payload string.
        /// Each call creates a fresh HttpClient to avoid timeout reuse issues.
        /// </summary>
        public async Task SendRequestsAsync(RequestConfig config, string jsonPayload)
        {
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            // Create a fresh HttpClient per test run to avoid stale timeout/handler issues
            using var httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds)
            };

            var results = new List<TestResult>();
            var overallStopwatch = Stopwatch.StartNew();

            // Set up semaphore for concurrency control
            using var semaphore = new SemaphoreSlim(config.ConcurrentRequests);

            var tasks = new List<Task>();
            int completedCount = 0;

            for (int i = 0; i < config.NumberOfRequests; i++)
            {
                if (token.IsCancellationRequested) break;

                var requestNumber = i + 1;

                // Apply delay between requests (not before the first one)
                if (i > 0 && config.DelayBetweenRequestsMs > 0)
                {
                    try
                    {
                        await Task.Delay(config.DelayBetweenRequestsMs, token);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                }

                await semaphore.WaitAsync(token);

                var task = Task.Run(async () =>
                {
                    try
                    {
                        var result = await SendSingleRequestAsync(httpClient, config, jsonPayload, requestNumber, token);
                        lock (results) { results.Add(result); }
                        OnRequestCompleted?.Invoke(result);

                        var completed = Interlocked.Increment(ref completedCount);
                        OnProgressChanged?.Invoke(completed, config.NumberOfRequests);
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                }, token);

                tasks.Add(task);
            }

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                // Expected on cancellation
            }

            overallStopwatch.Stop();

            var summary = BuildSummary(results, overallStopwatch.Elapsed.TotalMilliseconds);
            OnTestCompleted?.Invoke(summary);
        }

        private async Task<TestResult> SendSingleRequestAsync(HttpClient httpClient, RequestConfig config,
            string jsonPayload, int requestNumber, CancellationToken token)
        {
            var result = new TestResult
            {
                RequestNumber = requestNumber,
                Timestamp = DateTime.Now
            };

            var sw = Stopwatch.StartNew();

            try
            {
                var request = new HttpRequestMessage
                {
                    RequestUri = new Uri(config.Url),
                    Method = config.Method switch
                    {
                        Models.HttpMethod.GET => System.Net.Http.HttpMethod.Get,
                        Models.HttpMethod.POST => System.Net.Http.HttpMethod.Post,
                        Models.HttpMethod.PUT => System.Net.Http.HttpMethod.Put,
                        Models.HttpMethod.PATCH => System.Net.Http.HttpMethod.Patch,
                        Models.HttpMethod.DELETE => System.Net.Http.HttpMethod.Delete,
                        _ => System.Net.Http.HttpMethod.Post
                    }
                };

                // Add custom headers
                foreach (var header in config.Headers.Where(h => h.IsEnabled && !string.IsNullOrWhiteSpace(h.Key)))
                {
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value ?? "");
                }

                // Add body for non-GET methods (or when payload exists)
                if (config.Method != Models.HttpMethod.GET && !string.IsNullOrEmpty(jsonPayload))
                {
                    request.Content = config.ContentType switch
                    {
                        ContentType.ApplicationJson => new StringContent(jsonPayload, Encoding.UTF8, "application/json"),
                        ContentType.FormUrlEncoded => BuildFormContent(jsonPayload),
                        ContentType.TextPlain => new StringContent(jsonPayload, Encoding.UTF8, "text/plain"),
                        ContentType.ApplicationXml => new StringContent(jsonPayload, Encoding.UTF8, "application/xml"),
                        _ => new StringContent(jsonPayload, Encoding.UTF8, "application/json")
                    };
                }

                var response = await httpClient.SendAsync(request, token);

                sw.Stop();

                var body = await response.Content.ReadAsStringAsync(token);

                // Try to pretty-print JSON responses
                try
                {
                    if (response.Content.Headers.ContentType?.MediaType?.Contains("json") == true)
                    {
                        var parsed = Newtonsoft.Json.Linq.JToken.Parse(body);
                        body = parsed.ToString(Formatting.Indented);
                    }
                }
                catch { /* keep raw body */ }

                result.StatusCode = (int)response.StatusCode;
                result.StatusDescription = response.ReasonPhrase ?? string.Empty;
                result.ResponseBody = body;
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = response.IsSuccessStatusCode;
                result.ResponseSizeBytes = Encoding.UTF8.GetByteCount(body);
            }
            catch (TaskCanceledException) when (token.IsCancellationRequested)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = false;
                result.ErrorMessage = "Cancelled by user";
            }
            catch (TaskCanceledException)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = false;
                result.ErrorMessage = $"Timed out after {config.TimeoutSeconds}s";
            }
            catch (HttpRequestException ex)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = false;
                result.ErrorMessage = $"HTTP Error: {ex.Message}";
                if (ex.InnerException != null)
                    result.ErrorMessage += $" ({ex.InnerException.Message})";
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = false;
                result.ErrorMessage = $"{ex.GetType().Name}: {ex.Message}";
            }

            return result;
        }

        private static FormUrlEncodedContent BuildFormContent(string jsonPayload)
        {
            try
            {
                var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(jsonPayload);
                if (dict != null && dict.Count > 0)
                    return new FormUrlEncodedContent(dict);
            }
            catch { }

            // If JSON can't be flattened to key-value pairs, return empty form
            return new FormUrlEncodedContent(new Dictionary<string, string>());
        }

        private static TestSummary BuildSummary(List<TestResult> results, double totalElapsedMs)
        {
            if (results.Count == 0)
            {
                return new TestSummary
                {
                    TotalRequests = 0,
                    TotalElapsedMs = totalElapsedMs
                };
            }

            var successResults = results.Where(r => r.IsSuccess).ToList();
            var responseTimes = results.Select(r => r.ElapsedMs).ToList();

            return new TestSummary
            {
                TotalRequests = results.Count,
                SuccessCount = successResults.Count,
                FailureCount = results.Count - successResults.Count,
                AverageResponseMs = responseTimes.Average(),
                MinResponseMs = responseTimes.Min(),
                MaxResponseMs = responseTimes.Max(),
                TotalElapsedMs = totalElapsedMs,
                RequestsPerSecond = totalElapsedMs > 0 ? results.Count / (totalElapsedMs / 1000.0) : 0
            };
        }
    }
}
