using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Payloader.Converters
{
    public class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool boolValue = (bool)value;
            if (parameter?.ToString() == "Invert") boolValue = !boolValue;
            return boolValue ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (Visibility)value == Visibility.Visible;
        }
    }

    public class SuccessToColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isSuccess)
            {
                return isSuccess
                    ? new SolidColorBrush(Color.FromRgb(76, 175, 80))   // Green
                    : new SolidColorBrush(Color.FromRgb(244, 67, 54));  // Red
            }
            return new SolidColorBrush(Colors.Gray);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class StatusCodeToColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is int code)
            {
                return code switch
                {
                    >= 200 and < 300 => new SolidColorBrush(Color.FromRgb(76, 175, 80)),
                    >= 300 and < 400 => new SolidColorBrush(Color.FromRgb(255, 152, 0)),
                    >= 400 and < 500 => new SolidColorBrush(Color.FromRgb(244, 67, 54)),
                    >= 500 => new SolidColorBrush(Color.FromRgb(183, 28, 28)),
                    _ => new SolidColorBrush(Colors.Gray)
                };
            }
            return new SolidColorBrush(Colors.Gray);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class NullToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool invert = parameter?.ToString() == "Invert";
            bool isNull = value == null;
            if (invert) isNull = !isNull;
            return isNull ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class FieldTypeToIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Models.FieldType ft)
            {
                return ft switch
                {
                    Models.FieldType.String => "Aa",
                    Models.FieldType.Integer => "#",
                    Models.FieldType.Number => "#.#",
                    Models.FieldType.Boolean => "☑",
                    Models.FieldType.Object => "{ }",
                    Models.FieldType.Array => "[ ]",
                    Models.FieldType.DateTime => "📅",
                    Models.FieldType.Email => "@",
                    Models.FieldType.Uri => "🔗",
                    _ => "?"
                };
            }
            return "?";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class StringToThicknessConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string s)
            {
                var parts = s.Split(',');
                if (parts.Length == 4
                    && double.TryParse(parts[0], out var l)
                    && double.TryParse(parts[1], out var t)
                    && double.TryParse(parts[2], out var r)
                    && double.TryParse(parts[3], out var b))
                {
                    return new Thickness(l, t, r, b);
                }
            }
            return new Thickness(0);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
