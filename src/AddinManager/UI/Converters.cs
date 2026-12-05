using System;
using System.Globalization;
using System.Windows.Data;

namespace Grid.AddinManager.UI
{
    /// <summary>" › " after a menu's name when the tool sits inside a split button or pull-down; nothing otherwise.</summary>
    public sealed class GroupArrowConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is bool b && b ? " › " : "";

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
