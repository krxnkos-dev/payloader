using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Payloader.Models;
using Payloader.Services;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace Payloader.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        private readonly PayloadSender _sender;

        private string _rawPayloadText = string.Empty;
        private bool _isRunning;
        private bool _isRawMode;
        private int _progressValue;
        private int _progressMax = 100;
        private string _statusText = "Ready — Load a schema or paste a JSON payload to get started";
        private TestResult? _selectedResult;
        private string _selectedResponseBody = string.Empty;
        private int _selectedTabIndex;
        private string _logText = string.Empty;

        public RequestConfig Config { get; } = new RequestConfig();
        public ObservableCollection<PayloadField> Fields { get; } = new();
        public ObservableCollection<TestResult> Results { get; } = new();
        public TestSummary? Summary { get; private set; }

        #region Properties

        public string RawPayloadText
        {
            get => _rawPayloadText;
            set => SetProperty(ref _rawPayloadText, value);
        }

        public bool IsRunning
        {
            get => _isRunning;
            set
            {
                SetProperty(ref _isRunning, value);
                OnPropertyChanged(nameof(IsNotRunning));
            }
        }

        public bool IsNotRunning => !IsRunning;

        public bool IsRawMode
        {
            get => _isRawMode;
            set => SetProperty(ref _isRawMode, value);
        }

        public int ProgressValue
        {
            get => _progressValue;
            set => SetProperty(ref _progressValue, value);
        }

        public int ProgressMax
        {
            get => _progressMax;
            set => SetProperty(ref _progressMax, value);
        }

        public string StatusText
        {
            get => _statusText;
            set => SetProperty(ref _statusText, value);
        }

        public TestResult? SelectedResult
        {
            get => _selectedResult;
            set
            {
                SetProperty(ref _selectedResult, value);
                SelectedResponseBody = value?.ResponseBody ?? string.Empty;
            }
        }

        public string SelectedResponseBody
        {
            get => _selectedResponseBody;
            set => SetProperty(ref _selectedResponseBody, value);
        }

        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set => SetProperty(ref _selectedTabIndex, value);
        }

        public string LogText
        {
            get => _logText;
            set => SetProperty(ref _logText, value);
        }

        public Array HttpMethods => Enum.GetValues(typeof(Models.HttpMethod));
        public Array ContentTypes => Enum.GetValues(typeof(ContentType));

        #endregion

        #region Commands

        public ICommand LoadSchemaCommand { get; }
        public ICommand PastePayloadCommand { get; }
        public ICommand ParsePayloadCommand { get; }
        public ICommand SendRequestsCommand { get; }
        public ICommand CancelCommand { get; }
        public ICommand ClearResultsCommand { get; }
        public ICommand AddHeaderCommand { get; }
        public ICommand RemoveHeaderCommand { get; }
        public ICommand AddFieldCommand { get; }
        public ICommand RemoveFieldCommand { get; }
        public ICommand ToggleRawModeCommand { get; }
        public ICommand ExportResultsCommand { get; }
        public ICommand ClearLogCommand { get; }

        #endregion

        public MainViewModel()
        {
            _sender = new PayloadSender();
            _sender.OnRequestCompleted += OnRequestCompleted;
            _sender.OnProgressChanged += OnProgressChanged;
            _sender.OnTestCompleted += OnTestCompleted;

            LoadSchemaCommand = new RelayCommand(LoadSchema);
            PastePayloadCommand = new RelayCommand(PastePayload);
            ParsePayloadCommand = new RelayCommand(ParsePayload);
            SendRequestsCommand = new RelayCommand(async _ => await SendRequests(), _ => !IsRunning);
            CancelCommand = new RelayCommand(CancelRequests, () => IsRunning);
            ClearResultsCommand = new RelayCommand(ClearResults);
            AddHeaderCommand = new RelayCommand(AddHeader);
            RemoveHeaderCommand = new RelayCommand(RemoveHeader);
            AddFieldCommand = new RelayCommand(AddField);
            RemoveFieldCommand = new RelayCommand(RemoveField);
            ToggleRawModeCommand = new RelayCommand(ToggleRawMode);
            ExportResultsCommand = new RelayCommand(ExportResults);
            ClearLogCommand = new RelayCommand(() => LogText = string.Empty);

            // Add default header slots
            Config.Headers.Add(new HeaderEntry { Key = "Authorization", Value = "", IsEnabled = false });
            Config.Headers.Add(new HeaderEntry { Key = "Content-Type", Value = "application/json", IsEnabled = false });

            Log("Application started. Load a JSON schema file or paste a sample JSON body to begin.");
        }

        #region Logging

        private void Log(string message)
        {
            var timestamp = DateTime.Now.ToString("HH:mm:ss");
            var line = $"[{timestamp}] {message}";
            LogText = string.IsNullOrEmpty(LogText) ? line : $"{LogText}\n{line}";
        }

        #endregion

        #region Command Implementations

        private void LoadSchema()
        {
            Log("Opening file dialog...");
            var dialog = new OpenFileDialog
            {
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                Title = "Load JSON Schema or Sample Payload"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    var json = File.ReadAllText(dialog.FileName);
                    var fileName = Path.GetFileName(dialog.FileName);
                    var fileSize = new FileInfo(dialog.FileName).Length;
                    Log($"Loaded file: {fileName} ({fileSize} bytes)");

                    RawPayloadText = json;
                    ParseJsonToFields(json);
                    StatusText = $"✓ Loaded \"{fileName}\" — {Fields.Count} field(s) extracted";
                }
                catch (Exception ex)
                {
                    var msg = $"Failed to load file: {ex.Message}";
                    Log($"ERROR: {msg}");
                    StatusText = $"✗ {msg}";
                    MessageBox.Show(msg, "File Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                Log("File dialog cancelled.");
            }
        }

        private void PastePayload()
        {
            Log("Attempting to paste from clipboard...");
            try
            {
                var text = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(text))
                {
                    var msg = "Clipboard is empty or does not contain text. Copy a JSON payload first.";
                    Log($"WARNING: {msg}");
                    StatusText = $"⚠ {msg}";
                    MessageBox.Show(msg, "Empty Clipboard", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                Log($"Clipboard text received ({text.Length} chars). Parsing...");
                RawPayloadText = text;
                ParseJsonToFields(text);
                StatusText = $"✓ Pasted from clipboard — {Fields.Count} field(s) extracted";
            }
            catch (Exception ex)
            {
                var msg = $"Failed to paste: {ex.Message}";
                Log($"ERROR: {msg}");
                StatusText = $"✗ {msg}";
                MessageBox.Show(msg, "Paste Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ParsePayload()
        {
            if (string.IsNullOrWhiteSpace(RawPayloadText))
            {
                var msg = "No JSON text to parse. Type or paste a JSON body in the editor first.";
                Log($"WARNING: {msg}");
                StatusText = $"⚠ {msg}";
                MessageBox.Show(msg, "No Input", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Log($"Parsing raw JSON ({RawPayloadText.Length} chars)...");
            try
            {
                ParseJsonToFields(RawPayloadText);
                StatusText = $"✓ JSON parsed — {Fields.Count} field(s) extracted";
                IsRawMode = false;
                Log("Raw mode closed, fields are now editable.");
            }
            catch (Exception ex)
            {
                var msg = $"Failed to parse JSON: {ex.Message}";
                Log($"ERROR: {msg}");
                StatusText = $"✗ {msg}";
                MessageBox.Show(msg, "Parse Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ParseJsonToFields(string json)
        {
            Fields.Clear();

            // First, validate that it's valid JSON at all
            JToken parsedToken;
            try
            {
                parsedToken = JToken.Parse(json);
            }
            catch (JsonReaderException ex)
            {
                var msg = $"Invalid JSON syntax at line {ex.LineNumber}, position {ex.LinePosition}: {ex.Message}";
                Log($"ERROR: {msg}");
                StatusText = $"✗ Invalid JSON — check syntax at line {ex.LineNumber}";
                MessageBox.Show(msg, "Invalid JSON", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ObservableCollection<PayloadField>? parsed = null;
            string parseMethod = "";

            // Strategy 1: Try as JSON Schema (has "type":"object" and "properties")
            if (parsedToken is JObject jObj && jObj.ContainsKey("properties"))
            {
                Log("Detected JSON Schema format (has 'properties' key). Parsing as schema...");
                try
                {
                    parsed = SchemaParser.ParseJsonSchema(json);
                    parseMethod = "JSON Schema";
                    Log($"Schema parsing succeeded: {parsed.Count} top-level field(s) found.");
                }
                catch (Exception ex)
                {
                    Log($"Schema parsing failed: {ex.Message}. Falling back to sample payload mode...");
                }
            }

            // Strategy 2: Try as sample JSON payload
            if (parsed == null || parsed.Count == 0)
            {
                Log("Parsing as sample JSON payload (inferring types from values)...");
                try
                {
                    parsed = SchemaParser.ParseSamplePayload(json);
                    parseMethod = "Sample Payload";
                    Log($"Sample payload parsing succeeded: {parsed.Count} top-level field(s) found.");
                }
                catch (Exception ex)
                {
                    var msg = $"Could not parse JSON as schema or payload: {ex.Message}";
                    Log($"ERROR: {msg}");
                    StatusText = $"✗ {msg}";
                    MessageBox.Show(msg, "Parse Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            if (parsed == null || parsed.Count == 0)
            {
                Log("WARNING: JSON was valid but no fields were extracted. The JSON may be empty or an unsupported structure.");
                StatusText = "⚠ Valid JSON but no fields found — try a different payload";
                return;
            }

            // Add all parsed fields
            foreach (var field in parsed)
            {
                Fields.Add(field);
            }

            // Count total fields including nested
            int totalFields = CountFieldsRecursive(Fields);

            Log($"SUCCESS: Extracted {Fields.Count} top-level field(s), {totalFields} total (including nested) via {parseMethod}");

            // Log each field for transparency
            foreach (var field in Fields)
            {
                LogField(field, "  ");
            }

            // Pretty-print the raw text
            try
            {
                RawPayloadText = parsedToken.ToString(Formatting.Indented);
            }
            catch { /* keep original text */ }
        }

        private void LogField(PayloadField field, string indent)
        {
            var reqStr = field.IsRequired ? " (required)" : "";
            var valStr = string.IsNullOrEmpty(field.Value) ? "" : $" = \"{field.Value}\"";
            Log($"{indent}• {field.Name} [{field.FieldType}]{reqStr}{valStr}");
            foreach (var child in field.Children)
            {
                LogField(child, indent + "  ");
            }
        }

        private int CountFieldsRecursive(ObservableCollection<PayloadField> fields)
        {
            int count = fields.Count;
            foreach (var f in fields)
                count += CountFieldsRecursive(f.Children);
            return count;
        }

        private async Task SendRequests()
        {
            // Validate URL
            if (string.IsNullOrWhiteSpace(Config.Url))
            {
                var msg = "Please enter a target URL (e.g. https://api.example.com/endpoint)";
                Log($"WARNING: {msg}");
                StatusText = $"⚠ {msg}";
                MessageBox.Show(msg, "Missing URL", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!Uri.TryCreate(Config.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                var msg = $"Invalid URL: \"{Config.Url}\". Must start with http:// or https://";
                Log($"WARNING: {msg}");
                StatusText = $"⚠ {msg}";
                MessageBox.Show(msg, "Invalid URL", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Determine payload source
            string payloadJson;
            if (IsRawMode && !string.IsNullOrWhiteSpace(RawPayloadText))
            {
                // Use raw JSON directly
                try
                {
                    var token = JToken.Parse(RawPayloadText);
                    payloadJson = token.ToString(Formatting.None);
                    Log($"Using RAW JSON payload ({payloadJson.Length} chars)");
                }
                catch (Exception ex)
                {
                    var msg = $"Raw JSON is invalid: {ex.Message}";
                    Log($"ERROR: {msg}");
                    StatusText = $"✗ {msg}";
                    MessageBox.Show(msg, "Invalid Payload", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }
            else if (Fields.Count > 0)
            {
                // Build from fields
                var payloadObj = SchemaParser.BuildPayload(Fields);
                payloadJson = payloadObj.ToString(Formatting.None);
                Log($"Built payload from {Fields.Count} field(s): {payloadJson.Length} chars");
            }
            else if (!string.IsNullOrWhiteSpace(RawPayloadText))
            {
                // No fields but raw text exists — try to use it
                try
                {
                    var token = JToken.Parse(RawPayloadText);
                    payloadJson = token.ToString(Formatting.None);
                    Log($"No fields loaded, using raw JSON text as payload ({payloadJson.Length} chars)");
                }
                catch
                {
                    payloadJson = "{}";
                    Log("WARNING: No fields and raw text is not valid JSON — sending empty payload {}");
                }
            }
            else
            {
                // GET requests don't need a body, others warn
                if (Config.Method == Models.HttpMethod.GET)
                {
                    payloadJson = "";
                    Log("GET request — no payload body needed.");
                }
                else
                {
                    payloadJson = "{}";
                    Log("WARNING: No payload configured — sending empty JSON body {}");
                }
            }

            IsRunning = true;
            Results.Clear();
            Summary = null;
            OnPropertyChanged(nameof(Summary));
            ProgressValue = 0;
            ProgressMax = Config.NumberOfRequests;
            SelectedTabIndex = 0; // Switch to Results tab

            var enabledHeaders = Config.Headers.Where(h => h.IsEnabled && !string.IsNullOrWhiteSpace(h.Key)).ToList();

            Log("─────────────────────────────────────────");
            Log($"STARTING PRESSURE TEST");
            Log($"  Target: {Config.Method} {Config.Url}");
            Log($"  Requests: {Config.NumberOfRequests} | Concurrent: {Config.ConcurrentRequests} | Delay: {Config.DelayBetweenRequestsMs}ms");
            Log($"  Timeout: {Config.TimeoutSeconds}s | Content-Type: {Config.ContentTypeString}");
            Log($"  Headers: {enabledHeaders.Count} enabled");
            if (Config.Method != Models.HttpMethod.GET)
                Log($"  Payload: {payloadJson.Length} chars");
            Log("─────────────────────────────────────────");

            StatusText = $"▶ Sending {Config.NumberOfRequests} {Config.Method} request(s) to {uri.Host}...";

            try
            {
                await _sender.SendRequestsAsync(Config, payloadJson);
            }
            catch (OperationCanceledException)
            {
                Log("Test cancelled by user.");
                StatusText = "⊘ Test cancelled by user";
            }
            catch (Exception ex)
            {
                var msg = $"Request failed: {ex.Message}";
                Log($"ERROR: {msg}");
                StatusText = $"✗ {msg}";
                MessageBox.Show(msg, "Request Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsRunning = false;
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private void CancelRequests()
        {
            _sender.Cancel();
            Log("Cancel requested — waiting for in-flight requests to complete...");
            StatusText = "⊘ Cancelling...";
        }

        private void ClearResults()
        {
            var count = Results.Count;
            Results.Clear();
            Summary = null;
            OnPropertyChanged(nameof(Summary));
            ProgressValue = 0;
            SelectedResponseBody = string.Empty;
            SelectedResult = null;
            Log($"Cleared {count} result(s).");
            StatusText = "Results cleared — ready for next test";
        }

        private void AddHeader()
        {
            Config.Headers.Add(new HeaderEntry { Key = "", Value = "", IsEnabled = true });
            Log("Added new header row.");
        }

        private void RemoveHeader(object? param)
        {
            if (param is HeaderEntry header)
            {
                Config.Headers.Remove(header);
                Log($"Removed header: \"{header.Key}\"");
            }
        }

        private void AddField()
        {
            Fields.Add(new PayloadField
            {
                Name = "newField",
                FieldType = FieldType.String,
                Value = ""
            });
            Log("Added new payload field: \"newField\" (string)");
            StatusText = $"Field added — {Fields.Count} field(s) total";
        }

        private void RemoveField(object? param)
        {
            if (param is PayloadField field)
            {
                var name = field.Name;
                if (!RemoveFieldRecursive(Fields, field))
                {
                    Fields.Remove(field);
                }
                Log($"Removed field: \"{name}\"");
                StatusText = $"Field removed — {Fields.Count} field(s) remaining";
            }
        }

        private bool RemoveFieldRecursive(ObservableCollection<PayloadField> collection, PayloadField target)
        {
            if (collection.Remove(target)) return true;

            foreach (var field in collection)
            {
                if (RemoveFieldRecursive(field.Children, target)) return true;
            }
            return false;
        }

        private void ToggleRawMode()
        {
            IsRawMode = !IsRawMode;

            if (IsRawMode)
            {
                if (Fields.Count > 0)
                {
                    // Build JSON from current fields
                    var payload = SchemaParser.BuildPayload(Fields);
                    RawPayloadText = payload.ToString(Formatting.Indented);
                    Log($"Raw mode ON — generated JSON from {Fields.Count} field(s)");
                }
                else
                {
                    Log("Raw mode ON — type or paste your JSON payload directly");
                }
                StatusText = "Raw JSON editor — edit payload directly or click Parse JSON when done";
            }
            else
            {
                Log("Raw mode OFF — editing via field UI");
                StatusText = Fields.Count > 0
                    ? $"Field editor — {Fields.Count} field(s)"
                    : "Field editor — load a schema or paste JSON to populate fields";
            }
        }

        private void ExportResults()
        {
            if (Results.Count == 0)
            {
                MessageBox.Show("No results to export. Run a test first.", "No Data",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|JSON files (*.json)|*.json",
                Title = "Export Results",
                FileName = $"payloader-results-{DateTime.Now:yyyyMMdd-HHmmss}"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    if (dialog.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    {
                        ExportAsCsv(dialog.FileName);
                    }
                    else
                    {
                        ExportAsJson(dialog.FileName);
                    }
                    var msg = $"Exported {Results.Count} result(s) to {Path.GetFileName(dialog.FileName)}";
                    Log(msg);
                    StatusText = $"✓ {msg}";
                }
                catch (Exception ex)
                {
                    var msg = $"Export failed: {ex.Message}";
                    Log($"ERROR: {msg}");
                    StatusText = $"✗ {msg}";
                    MessageBox.Show(msg, "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ExportAsCsv(string path)
        {
            var lines = new List<string> { "Request #,Status,Time (ms),Size,Timestamp,Success,Error" };
            foreach (var r in Results)
            {
                lines.Add($"{r.RequestNumber},\"{r.StatusDisplay}\",{r.ElapsedMs:F1},\"{r.SizeDisplay}\",{r.TimestampDisplay},{r.IsSuccess},\"{r.ErrorMessage}\"");
            }
            File.WriteAllLines(path, lines);
        }

        private void ExportAsJson(string path)
        {
            var export = new
            {
                ExportedAt = DateTime.Now.ToString("O"),
                Config = new
                {
                    Config.Url,
                    Method = Config.Method.ToString(),
                    Config.NumberOfRequests,
                    Config.ConcurrentRequests,
                    Config.DelayBetweenRequestsMs,
                    Config.TimeoutSeconds,
                    ContentType = Config.ContentTypeString
                },
                Summary = Summary,
                Results = Results.Select(r => new
                {
                    r.RequestNumber,
                    r.StatusCode,
                    r.StatusDescription,
                    r.ElapsedMs,
                    r.IsSuccess,
                    r.ErrorMessage,
                    r.ResponseSizeBytes,
                    Timestamp = r.TimestampDisplay
                })
            };
            File.WriteAllText(path, JsonConvert.SerializeObject(export, Formatting.Indented));
        }

        #endregion

        #region Event Handlers

        private void OnRequestCompleted(TestResult result)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                Results.Add(result);
                if (result.IsSuccess)
                {
                    Log($"  #{result.RequestNumber} → {result.StatusCode} {result.StatusDescription} ({result.ElapsedMs:F0}ms, {result.SizeDisplay})");
                }
                else
                {
                    Log($"  #{result.RequestNumber} → FAILED: {result.ErrorMessage} ({result.ElapsedMs:F0}ms)");
                }
            });
        }

        private void OnProgressChanged(int current, int total)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                ProgressValue = current;
                var pct = total > 0 ? (int)((double)current / total * 100) : 0;
                StatusText = $"▶ Sending... {current}/{total} ({pct}%)";
            });
        }

        private void OnTestCompleted(TestSummary summary)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                Summary = summary;
                OnPropertyChanged(nameof(Summary));
                IsRunning = false;

                Log("─────────────────────────────────────────");
                Log($"TEST COMPLETE");
                Log($"  Total: {summary.TotalRequests} | Pass: {summary.SuccessCount} | Fail: {summary.FailureCount}");
                Log($"  Success Rate: {summary.SuccessRate:F1}%");
                Log($"  Avg: {summary.AverageResponseMs:F1}ms | Min: {summary.MinResponseMs:F1}ms | Max: {summary.MaxResponseMs:F1}ms");
                Log($"  Throughput: {summary.RequestsPerSecond:F1} req/s | Total Time: {summary.TotalElapsedMs:F0}ms");
                Log("─────────────────────────────────────────");

                if (summary.FailureCount == 0)
                    StatusText = $"✓ Complete — All {summary.TotalRequests} requests succeeded — Avg: {summary.AverageResponseMs:F0}ms — {summary.RequestsPerSecond:F1} req/s";
                else if (summary.SuccessCount == 0)
                    StatusText = $"✗ Complete — All {summary.TotalRequests} requests failed";
                else
                    StatusText = $"⚠ Complete — {summary.SuccessCount}/{summary.TotalRequests} succeeded ({summary.SuccessRate:F1}%) — Avg: {summary.AverageResponseMs:F0}ms";
            });
        }

        #endregion
    }
}
