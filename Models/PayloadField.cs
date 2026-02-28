using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Payloader.Models
{
    public enum FieldType
    {
        String,
        Integer,
        Number,
        Boolean,
        Array,
        Object,
        DateTime,
        Email,
        Uri
    }

    public class PayloadField : INotifyPropertyChanged
    {
        private string _name = string.Empty;
        private string _value = string.Empty;
        private FieldType _fieldType = FieldType.String;
        private bool _isRequired;
        private string _description = string.Empty;
        private string _placeholder = string.Empty;
        private int _depth;
        private bool _isExpanded = true;
        private string _parentPath = string.Empty;

        public string Name
        {
            get => _name;
            set { _name = value; OnPropertyChanged(); OnPropertyChanged(nameof(FullPath)); }
        }

        public string Value
        {
            get => _value;
            set { _value = value; OnPropertyChanged(); }
        }

        public FieldType FieldType
        {
            get => _fieldType;
            set { _fieldType = value; OnPropertyChanged(); OnPropertyChanged(nameof(FieldTypeDisplay)); }
        }

        public string FieldTypeDisplay => FieldType.ToString().ToLower();

        public bool IsRequired
        {
            get => _isRequired;
            set { _isRequired = value; OnPropertyChanged(); }
        }

        public string Description
        {
            get => _description;
            set { _description = value; OnPropertyChanged(); }
        }

        public string Placeholder
        {
            get => _placeholder;
            set { _placeholder = value; OnPropertyChanged(); }
        }

        public int Depth
        {
            get => _depth;
            set { _depth = value; OnPropertyChanged(); OnPropertyChanged(nameof(IndentMargin)); }
        }

        public string IndentMargin => $"{Depth * 24},0,0,0";

        public bool IsExpanded
        {
            get => _isExpanded;
            set { _isExpanded = value; OnPropertyChanged(); }
        }

        public string ParentPath
        {
            get => _parentPath;
            set { _parentPath = value; OnPropertyChanged(); OnPropertyChanged(nameof(FullPath)); }
        }

        public string FullPath => string.IsNullOrEmpty(ParentPath) ? Name : $"{ParentPath}.{Name}";

        public ObservableCollection<PayloadField> Children { get; set; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
