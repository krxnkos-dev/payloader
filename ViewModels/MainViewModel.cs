using Microsoft.Win32;
using Newtonsoft.Json;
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
        private string _statusText = "Ready";
        private TestResult? _selectedResult;
        private string _selectedResponseBody = string.Empty;
        private int _selectedTabIndex;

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
            SendRequestsCommand = new RelayCommand(async () => await SendRequests(), () => !IsRunning);
            CancelCommand = new RelayCommand(CancelRequests, () => IsRunning);
            ClearResultsCommand = new RelayCommand(ClearResults);
            AddHeaderCommand = new RelayCommand(AddHeader);
            RemoveHeaderCommand = new RelayCommand(RemoveHeader);
            AddFieldCommand = new RelayCommand(AddField);
            RemoveFieldCommand = new RelayCommand(RemoveField);
            ToggleRawModeCommand = new RelayCommand(ToggleRawMode);
            ExportResultsCommand = new RelayCommand(ExportResults);

            // Add default Authorization header slot
            Config.Headers.Add(new HeaderEntry { Key = "Authorization", Value = "", IsEnabled = false });
        }

        #region Command Implementations

        private void LoadSchema()
        {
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
                    RawPayloadText = json;
                    ParseJsonToFields(json);
                    StatusText = $"Loaded: {Path.GetFileName(dialog.FileName)}";
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error loading file: {ex.Message}", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void PastePayload()
        {
            try
            {
                var text = Clipboard.GetText();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    RawPayloadText = text;
                    ParseJsonToFields(text);
                    StatusText = "Payload pasted from clipboard";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error pasting: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ParsePayload()
        {
            if (string.IsNullOrWhiteSpace(RawPayloadText))
            {
                MessageBox.Show("Please enter a JSON schema or sample payload.", "No Input",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                ParseJsonToFields(RawPayloadText);
                StatusText = "Payload parsed successfully";
                IsRawMode = false;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error parsing JSON: {ex.Message}", "Parse Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ParseJsonToFields(string json)
        {
            Fields.Clear();

            // Try as schema first, then as sample payload
            ObservableCollection<PayloadField> parsed;
            try
            {
                parsed = SchemaParser.ParseJsonSchema(json);
            }
            catch
            {
                parsed = SchemaParser.ParseSamplePayload(json);
            }

            foreach (var field in parsed)
            {
                Fields.Add(field);
            }

            // Try to pretty-print the raw text
            try
            {
                var obj = Newtonsoft.Json.Linq.JToken.Parse(json);
                RawPayloadText = obj.ToString(Formatting.Indented);
            }
            catch { }
        }

        private async Task SendRequests()
        {
            if (string.IsNullOrWhiteSpace(Config.Url))
            {
                MessageBox.Show("Please enter a URL.", "Missing URL",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!Uri.TryCreate(Config.Url, UriKind.Absolute, out _))
            {
                MessageBox.Show("Please enter a valid URL.", "Invalid URL",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            IsRunning = true;
            Results.Clear();
            Summary = null;
            OnPropertyChanged(nameof(Summary));
            ProgressValue = 0;
            ProgressMax = Config.NumberOfRequests;
            StatusText = $"Sending {Config.NumberOfRequests} requests...";

            // Switch to results tab
            SelectedTabIndex = 1;

            try
            {
                await _sender.SendRequestsAsync(Config, Fields);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}", "Request Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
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
            StatusText = "Cancelling...";
        }

        private void ClearResults()
        {
            Results.Clear();
            Summary = null;
            OnPropertyChanged(nameof(Summary));
            ProgressValue = 0;
            SelectedResponseBody = string.Empty;
            StatusText = "Results cleared";
        }

        private void AddHeader()
        {
            Config.Headers.Add(new HeaderEntry());
        }

        private void RemoveHeader(object? param)
        {
            if (param is HeaderEntry header)
            {
                Config.Headers.Remove(header);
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
        }

        private void RemoveField(object? param)
        {
            if (param is PayloadField field)
            {
                if (!RemoveFieldRecursive(Fields, field))
                {
                    Fields.Remove(field);
                }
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

            if (IsRawMode && Fields.Count > 0)
            {
                // Build JSON from fields
                var payload = SchemaParser.BuildPayload(Fields);
                RawPayloadText = payload.ToString(Formatting.Indented);
            }
        }

        private void ExportResults()
        {
            if (Results.Count == 0)
            {
                MessageBox.Show("No results to export.", "No Data",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|JSON files (*.json)|*.json",
                Title = "Export Results"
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
                    StatusText = $"Results exported to {Path.GetFileName(dialog.FileName)}";
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error exporting: {ex.Message}", "Export Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ExportAsCsv(string path)
        {
            var lines = new List<string> { "Request #,Status,Time (ms),Size,Timestamp,Error" };
            foreach (var r in Results)
            {
                lines.Add($"{r.RequestNumber},{r.StatusDisplay},{r.ElapsedMs:F1},{r.SizeDisplay},{r.TimestampDisplay},{r.ErrorMessage}");
            }
            File.WriteAllLines(path, lines);
        }

        private void ExportAsJson(string path)
        {
            var export = new
            {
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
            });
        }

        private void OnProgressChanged(int current, int total)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                ProgressValue = current;
                StatusText = $"Sending request {current} of {total}...";
            });
        }

        private void OnTestCompleted(TestSummary summary)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                Summary = summary;
                OnPropertyChanged(nameof(Summary));
                StatusText = $"Complete — {summary.SuccessCount}/{summary.TotalRequests} succeeded ({summary.SuccessRate:F1}%) — Avg: {summary.AverageResponseMs:F1}ms";
                IsRunning = false;
            });
        }

        #endregion
    }
}
