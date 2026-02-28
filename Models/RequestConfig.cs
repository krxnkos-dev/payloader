using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Payloader.Models
{
    public enum HttpMethod
    {
        GET,
        POST,
        PUT,
        PATCH,
        DELETE
    }

    public enum ContentType
    {
        ApplicationJson,
        FormUrlEncoded,
        MultipartFormData,
        TextPlain,
        ApplicationXml
    }

    public class RequestConfig : INotifyPropertyChanged
    {
        private string _url = string.Empty;
        private HttpMethod _method = HttpMethod.POST;
        private ContentType _contentType = ContentType.ApplicationJson;
        private int _numberOfRequests = 1;
        private int _delayBetweenRequestsMs;
        private int _concurrentRequests = 1;
        private int _timeoutSeconds = 30;
        private bool _followRedirects = true;

        public string Url
        {
            get => _url;
            set { _url = value; OnPropertyChanged(); }
        }

        public HttpMethod Method
        {
            get => _method;
            set { _method = value; OnPropertyChanged(); }
        }

        public ContentType ContentType
        {
            get => _contentType;
            set { _contentType = value; OnPropertyChanged(); OnPropertyChanged(nameof(ContentTypeString)); }
        }

        public string ContentTypeString => ContentType switch
        {
            ContentType.ApplicationJson => "application/json",
            ContentType.FormUrlEncoded => "application/x-www-form-urlencoded",
            ContentType.MultipartFormData => "multipart/form-data",
            ContentType.TextPlain => "text/plain",
            ContentType.ApplicationXml => "application/xml",
            _ => "application/json"
        };

        public int NumberOfRequests
        {
            get => _numberOfRequests;
            set { _numberOfRequests = Math.Max(1, value); OnPropertyChanged(); }
        }

        public int DelayBetweenRequestsMs
        {
            get => _delayBetweenRequestsMs;
            set { _delayBetweenRequestsMs = Math.Max(0, value); OnPropertyChanged(); }
        }

        public int ConcurrentRequests
        {
            get => _concurrentRequests;
            set { _concurrentRequests = Math.Clamp(value, 1, 100); OnPropertyChanged(); }
        }

        public int TimeoutSeconds
        {
            get => _timeoutSeconds;
            set { _timeoutSeconds = Math.Max(1, value); OnPropertyChanged(); }
        }

        public bool FollowRedirects
        {
            get => _followRedirects;
            set { _followRedirects = value; OnPropertyChanged(); }
        }

        public ObservableCollection<HeaderEntry> Headers { get; set; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class HeaderEntry : INotifyPropertyChanged
    {
        private string _key = string.Empty;
        private string _value = string.Empty;
        private bool _isEnabled = true;

        public string Key
        {
            get => _key;
            set { _key = value; OnPropertyChanged(); }
        }

        public string Value
        {
            get => _value;
            set { _value = value; OnPropertyChanged(); }
        }

        public bool IsEnabled
        {
            get => _isEnabled;
            set { _isEnabled = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
