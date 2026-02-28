using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Payloader.Models
{
    public class TestResult : INotifyPropertyChanged
    {
        private int _requestNumber;
        private int _statusCode;
        private string _statusDescription = string.Empty;
        private string _responseBody = string.Empty;
        private double _elapsedMs;
        private bool _isSuccess;
        private string _errorMessage = string.Empty;
        private DateTime _timestamp;
        private long _responseSizeBytes;

        public int RequestNumber
        {
            get => _requestNumber;
            set { _requestNumber = value; OnPropertyChanged(); }
        }

        public int StatusCode
        {
            get => _statusCode;
            set { _statusCode = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
        }

        public string StatusDescription
        {
            get => _statusDescription;
            set { _statusDescription = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
        }

        public string StatusDisplay => IsSuccess ? $"{StatusCode} {StatusDescription}" : $"Error: {ErrorMessage}";

        public string ResponseBody
        {
            get => _responseBody;
            set { _responseBody = value; OnPropertyChanged(); }
        }

        public double ElapsedMs
        {
            get => _elapsedMs;
            set { _elapsedMs = value; OnPropertyChanged(); OnPropertyChanged(nameof(ElapsedDisplay)); }
        }

        public string ElapsedDisplay => $"{ElapsedMs:F1} ms";

        public bool IsSuccess
        {
            get => _isSuccess;
            set { _isSuccess = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
        }

        public string ErrorMessage
        {
            get => _errorMessage;
            set { _errorMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
        }

        public DateTime Timestamp
        {
            get => _timestamp;
            set { _timestamp = value; OnPropertyChanged(); OnPropertyChanged(nameof(TimestampDisplay)); }
        }

        public string TimestampDisplay => Timestamp.ToString("HH:mm:ss.fff");

        public long ResponseSizeBytes
        {
            get => _responseSizeBytes;
            set { _responseSizeBytes = value; OnPropertyChanged(); OnPropertyChanged(nameof(SizeDisplay)); }
        }

        public string SizeDisplay
        {
            get
            {
                if (ResponseSizeBytes < 1024) return $"{ResponseSizeBytes} B";
                if (ResponseSizeBytes < 1024 * 1024) return $"{ResponseSizeBytes / 1024.0:F1} KB";
                return $"{ResponseSizeBytes / (1024.0 * 1024.0):F2} MB";
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
