using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Payloader.Models
{
    public class TestSummary : INotifyPropertyChanged
    {
        private int _totalRequests;
        private int _successCount;
        private int _failureCount;
        private double _averageResponseMs;
        private double _minResponseMs;
        private double _maxResponseMs;
        private double _totalElapsedMs;
        private double _requestsPerSecond;

        public int TotalRequests
        {
            get => _totalRequests;
            set { _totalRequests = value; OnPropertyChanged(); }
        }

        public int SuccessCount
        {
            get => _successCount;
            set { _successCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(SuccessRate)); }
        }

        public int FailureCount
        {
            get => _failureCount;
            set { _failureCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(SuccessRate)); }
        }

        public double SuccessRate => TotalRequests > 0 ? (double)SuccessCount / TotalRequests * 100 : 0;

        public double AverageResponseMs
        {
            get => _averageResponseMs;
            set { _averageResponseMs = value; OnPropertyChanged(); }
        }

        public double MinResponseMs
        {
            get => _minResponseMs;
            set { _minResponseMs = value; OnPropertyChanged(); }
        }

        public double MaxResponseMs
        {
            get => _maxResponseMs;
            set { _maxResponseMs = value; OnPropertyChanged(); }
        }

        public double TotalElapsedMs
        {
            get => _totalElapsedMs;
            set { _totalElapsedMs = value; OnPropertyChanged(); }
        }

        public double RequestsPerSecond
        {
            get => _requestsPerSecond;
            set { _requestsPerSecond = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
