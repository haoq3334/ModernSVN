using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Data;

namespace ModernSvn.Vsix
{
    public sealed class ViewportHeightConverter : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture)
            => value is double height && !double.IsNaN(height) && !double.IsInfinity(height) ? Math.Max(0, height - 8) : 0;
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public sealed class ViewportWidthConverter : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture)
            => value is double width && !double.IsNaN(width) && !double.IsInfinity(width) ? Math.Max(0, width - 12) : 0;
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public sealed class RelativeStatusPathConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type type, object parameter, CultureInfo culture)
        {
            var path = values.Length > 0 ? values[0] as string : null;
            var root = values.Length > 1 ? values[1] as string : null;
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return path ?? "";
            var prefix = root.Replace('/', '\\').TrimEnd('\\') + "\\";
            var normalized = path.Replace('/', '\\');
            return normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? normalized.Substring(prefix.Length) : path;
        }
        public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public sealed class StatusLabelConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type type, object parameter, CultureInfo culture)
        {
            string item = values.Length > 0 ? values[0] as string : null;
            string props = values.Length > 1 ? values[1] as string : null;
            var labels = new List<string>();
            switch (item)
            {
                case "modified": labels.Add("已修改"); break;
                case "added": labels.Add("待添加"); break;
                case "deleted": labels.Add("待删除"); break;
                case "missing": labels.Add("文件丢失"); break;
                case "unversioned": labels.Add("未版本化"); break;
                case "conflicted": labels.Add("内容冲突"); break;
                case "replaced": labels.Add("已替换"); break;
                case "obstructed": labels.Add("路径受阻"); break;
                case "external": labels.Add("外部项"); break;
                case "normal": case "none": break;
                default: if (!string.IsNullOrEmpty(item)) labels.Add(item); break;
            }
            if (props == "modified") labels.Add("属性修改");
            if (props == "conflicted") labels.Add("属性冲突");
            if (values.Length > 2 && values[2] is bool tree && tree) labels.Add("树冲突");
            if (values.Length > 3 && values[3] is bool copied && copied) labels.Add("复制");
            if (values.Length > 4 && values[4] is bool switched && switched) labels.Add("已切换");
            if (values.Length > 5 && values[5] is bool moved && moved) labels.Add("移动");
            return labels.Count == 0 ? "正常" : string.Join(" · ", labels);
        }
        public object[] ConvertBack(object value, Type[] types, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    public sealed class FirstResultLineConverter : IValueConverter
    {
        public object Convert(object value, Type type, object parameter, CultureInfo culture)
        {
            var text = value as string ?? "";
            var newline = text.IndexOfAny(new[] { '\r', '\n' });
            return newline < 0 ? text : text.Substring(0, newline);
        }
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
