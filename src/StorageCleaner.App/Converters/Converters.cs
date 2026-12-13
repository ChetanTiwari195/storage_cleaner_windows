using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using StorageCleaner.Core.Models;
using StorageCleaner.Core.Services;

namespace StorageCleaner.App.Converters
{
    public sealed class BytesToStringConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is long)
            {
                return PathHelper.FormatBytes((long)value);
            }
            if (value is int)
            {
                return PathHelper.FormatBytes((int)value);
            }
            return "0 B";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class SafetyToBrushConverter : IValueConverter
    {
        private static readonly SolidColorBrush SafeBrush = CreateFrozen(22, 163, 74);
        private static readonly SolidColorBrush ReviewBrush = CreateFrozen(217, 119, 6);
        private static readonly SolidColorBrush ProtectedBrush = CreateFrozen(220, 38, 38);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is SafetyLevel)
            {
                SafetyLevel level = (SafetyLevel)value;
                switch (level)
                {
                    case SafetyLevel.SafeCandidate: return SafeBrush;
                    case SafetyLevel.ReviewRequired: return ReviewBrush;
                    default: return ProtectedBrush;
                }
            }
            return ReviewBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }

        private static SolidColorBrush CreateFrozen(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    public sealed class SafetyToBgBrushConverter : IValueConverter
    {
        private static readonly SolidColorBrush SafeBg = CreateFrozen(220, 252, 231);
        private static readonly SolidColorBrush ReviewBg = CreateFrozen(254, 243, 199);
        private static readonly SolidColorBrush ProtectedBg = CreateFrozen(254, 226, 226);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is SafetyLevel)
            {
                SafetyLevel level = (SafetyLevel)value;
                switch (level)
                {
                    case SafetyLevel.SafeCandidate: return SafeBg;
                    case SafetyLevel.ReviewRequired: return ReviewBg;
                    default: return ProtectedBg;
                }
            }
            return ReviewBg;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }

        private static SolidColorBrush CreateFrozen(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    public sealed class SafetyToTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is SafetyLevel)
            {
                SafetyLevel level = (SafetyLevel)value;
                switch (level)
                {
                    case SafetyLevel.SafeCandidate: return "Safe Candidate";
                    case SafetyLevel.ReviewRequired: return "Review Required";
                    default: return "Protected";
                }
            }
            return "Review Required";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class CategoryToColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is FileCategory)
            {
                FileCategory cat = (FileCategory)value;
                switch (cat)
                {
                    case FileCategory.Temporary: return CreateFrozen(245, 158, 11);
                    case FileCategory.Cache: return CreateFrozen(14, 165, 233);
                    case FileCategory.Logs: return CreateFrozen(168, 85, 247);
                    case FileCategory.Downloads: return CreateFrozen(59, 130, 246);
                    case FileCategory.System: return CreateFrozen(239, 68, 68);
                    case FileCategory.Application: return CreateFrozen(100, 116, 139);
                    case FileCategory.EmptyFolder: return CreateFrozen(20, 184, 166);
                    case FileCategory.UserData: return CreateFrozen(34, 197, 94);
                    default: return CreateFrozen(148, 163, 184);
                }
            }
            return CreateFrozen(148, 163, 184);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }

        private static SolidColorBrush CreateFrozen(byte r, byte g, byte b)
        {
            SolidColorBrush bsh = new SolidColorBrush(Color.FromRgb(r, g, b));
            bsh.Freeze();
            return bsh;
        }
    }

    public sealed class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool flag = value is bool && (bool)value;
            if (parameter != null && string.Equals(parameter.ToString(), "Invert", StringComparison.OrdinalIgnoreCase))
            {
                flag = !flag;
            }
            return flag ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class EqualityToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || parameter == null) return Visibility.Collapsed;
            return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class UtcToLocalStringConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is DateTime)
            {
                DateTime dt = (DateTime)value;
                if (dt == DateTime.MinValue) return "-";
                return dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            }
            return "-";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
