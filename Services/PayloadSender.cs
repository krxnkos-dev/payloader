using Newtonsoft.Json;
using Payloader.Models;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text;

namespace Payloader.Services
{
    public class PayloadSender
    {
        private readonly HttpClient _httpClient;
        private CancellationTokenSource? _cts;

        public event Action<TestResult>? OnRequestCompleted;
        public event Action<int, int>? OnProgressChanged;
        public event Action<TestSummary>? OnTestCompleted;

        public PayloadSender()
        {
            _httpClient = new HttpClient();
        }

        public void Cancel()
        {
            _cts?.Cancel();
        }

        public async Task SendRequestsAsync(RequestConfig config, ObservableCollection<PayloadField> fields)
        {
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            _httpClient.Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds);

            var results = new List<TestResult>();
            var overallStopwatch = Stopwatch.StartNew();

            var payloadJson = SchemaParser.BuildPayload(fields);
            var jsonString = payloadJson.ToString(Formatting.None);

            // Set up semaphore for concurrency control
            using var semaphore = new SemaphoreSlim(config.ConcurrentRequests);

            var tasks = new List<Task>();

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
                        var result = await SendSingleRequestAsync(config, jsonString, requestNumber, token);
                        lock (results) { results.Add(result); }
                        OnRequestCompleted?.Invoke(result);
                        OnProgressChanged?.Invoke(requestNumber, config.NumberOfRequests);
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

        private async Task<TestResult> SendSingleRequestAsync(RequestConfig config, string jsonPayload,
            int requestNumber, CancellationToken token)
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

                // Add headers
                foreach (var header in config.Headers.Where(h => h.IsEnabled && !string.IsNullOrEmpty(h.Key)))
                {
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                // Add body (not for GET/DELETE typically, but allow it)
                if (config.Method != Models.HttpMethod.GET)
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

                var response = await _httpClient.SendAsync(request, token);

                sw.Stop();

                var body = await response.Content.ReadAsStringAsync(token);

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
                result.ErrorMessage = "Request cancelled";
            }
            catch (TaskCanceledException)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = false;
                result.ErrorMessage = "Request timed out";
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                result.IsSuccess = false;
                result.ErrorMessage = ex.Message;
            }

            return result;
        }

        private static FormUrlEncodedContent BuildFormContent(string jsonPayload)
        {
            try
            {
                var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(jsonPayload);
                if (dict != null)
                    return new FormUrlEncodedContent(dict);
            }
            catch { }

            return new FormUrlEncodedContent(new Dictionary<string, string>());
        }

        private static TestSummary BuildSummary(List<TestResult> results, double totalElapsedMs)
        {
            var successResults = results.Where(r => r.IsSuccess).ToList();
            var responseTimes = results.Select(r => r.ElapsedMs).ToList();

            return new TestSummary
            {
                TotalRequests = results.Count,
                SuccessCount = successResults.Count,
                FailureCount = results.Count - successResults.Count,
                AverageResponseMs = responseTimes.Count > 0 ? responseTimes.Average() : 0,
                MinResponseMs = responseTimes.Count > 0 ? responseTimes.Min() : 0,
                MaxResponseMs = responseTimes.Count > 0 ? responseTimes.Max() : 0,
                TotalElapsedMs = totalElapsedMs,
                RequestsPerSecond = totalElapsedMs > 0 ? results.Count / (totalElapsedMs / 1000.0) : 0
            };
        }
    }
}
