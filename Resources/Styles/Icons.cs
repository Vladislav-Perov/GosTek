/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Класс-хелпер для работы с векторными иконками и SVG Path Data
 * СОДЕРЖИМОЕ: Векторные пути (M...), хелпер разрешения иконок ResolvePath, создание элементов Path
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls.Shapes, Microsoft.Maui.Graphics
 * ==============================================================================
 */
using Microsoft.Maui.Controls.Shapes;
using MauiPath = Microsoft.Maui.Controls.Shapes.Path;

namespace GosTek.Resources.Styles;

public static class Icons
{
    public const string Sliders = "M4 21v-7m0-4V3m8 21v-9m0-4V3m8 21v-5m0-4V3M1 14h6m2-6h6m2 8h6";
    public const string Shield = "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z";
    public const string Camera = "M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z M12 17a4 4 0 1 0 0-8 4 4 0 0 0 0 8z";
    public const string Image = "M19 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V5a2 2 0 0 0-2-2z M8.5 10a1.5 1.5 0 1 0 0-3 1.5 1.5 0 0 0 0 3z M21 15l-5-5L5 21";
    public const string Folder = "M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z";
    public const string Save = "M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z M17 21v-8H7v8 M7 3v5h8";
    public const string Plus = "M12 5v14M5 12h14";
    public const string Copy = "M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2 M15 2H9a1 1 0 0 0-1 1v2a1 1 0 0 0 1 1h6a1 1 0 0 0 1-1V3a1 1 0 0 0-1-1z";
    public const string Calendar = "M19 4H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2z M16 2v4 M8 2v4 M3 10h18";
    public const string Star = "M12 2l3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l6.91-1.01L12 2z";
    public const string StarFilled = "M12 2l3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l6.91-1.01L12 2z";
    public const string Trash = "M3 6h18M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6m3 0V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2M10 11v6M14 11v6";
    public const string Eye = "M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z";
    public const string Sparkles = "M10 3l1.9 5.1L17 10l-5.1 1.9L10 17l-1.9-5.1L3 10l5.1-1.9L10 3z M19 13v8m-4-4h8 M19 3v4m-2-2h4";
    public const string User = "M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2 M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8z";
    public const string Bulb = "M9 18h6m-4 4h2m4-12a6 6 0 1 0-10 0c0 2.5 2 4 2 6h4c0-2 2-3.5 2-6z";
    public const string Info = "M12 22a10 10 0 1 0 0-20 10 10 0 0 0 0 20z M12 16v-4 M12 8h.01";
    public const string FileText = "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M16 13H8 M16 17H8 M10 9H8";
    public const string Check = "M20 6L9 17l-5-5";
    public const string AlertTriangle = "M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z M12 9v4 M12 17h.01";
    public const string Sun = "M12 1v2m0 18v2M4.22 4.22l1.42 1.42m12.72 12.72l1.42 1.42M1 12h2m18 0h2M4.22 19.78l1.42-1.42M18.36 5.64l1.42-1.42M12 17a5 5 0 1 0 0-10 5 5 0 0 0 0 10z";
    public const string Moon = "M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z";
    public const string Pen = "M12 20h9 M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4L16.5 3.5z";
    public const string Ruler = "M21.3 8.7l-5.6-5.6a1 1 0 0 0-1.4 0L2.7 14.7a1 1 0 0 0 0 1.4l5.6 5.6a1 1 0 0 0 1.4 0L21.3 10.1a1 1 0 0 0 0-1.4z M7.5 10.5l2 2 M10.5 7.5l2 2 M13.5 4.5l2 2";
    public const string Share = "M4 12v8a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-8 M16 6l-4-4-4 4 M12 2v13";
    public const string Send = "M22 2L11 13 M22 2l-7 20-4-9-9-4 20-7z";
    public const string Maximize = "M15 3h6v6 M9 21H3v-6 M21 3l-7 7 M3 21l7-7";
    public const string Minimize = "M4 14h6v6 M20 10h-6V4 M14 10l7-7 M10 14l-7 7";
    public const string Search = "M21 21l-4.35-4.35M17 10a7 7 0 1 1-14 0 7 7 0 0 1 14 0z";
    public const string Home = "M3 10l9-7 9 7v10H3z M9 20v-6h6v6";
    public const string Chat = "M5 4h14a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2h-9l-5 4v-4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M7 9h10 M7 13h7";
    public const string Close = "M6 6l12 12M18 6 6 18";
    public const string Table = "M5 4h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M3 9h18 M3 14h18 M10 9v11";
    public const string Code = "M8 6l-6 6 6 6 M16 6l6 6-6 6 M14 4l-4 16";
    public const string ZoomIn = Search + " M6.5 10h7 M10 6.5v7";
    public const string ZoomOut = Search + " M6.5 10h7";
    public const string ChevronDown = "M6 9l6 6 6-6";
    public const string ChevronUp = "M18 15l-6-6-6 6";
    public const string ChevronRight = "M9 18l6-6-6-6";
    public const string ChevronLeft = "M15 18l-6-6 6-6";
    public const string Menu = "M3 12h18M3 6h18M3 18h18";
    public const string Brain = "M9.5 2A2.5 2.5 0 0 1 12 4.5v15a2.5 2.5 0 0 1-4.96.44 2.5 2.5 0 0 1-2.96-3.08 3 3 0 0 1-.34-5.58 2.5 2.5 0 0 1 1.32-4.24 2.5 2.5 0 0 1 4.44-2.04zm5 0A2.5 2.5 0 0 1 19 4.5a2.5 2.5 0 0 1 1.32 4.24 3 3 0 0 1-.34 5.58 2.5 2.5 0 0 1-2.96 3.08A2.5 2.5 0 0 1 12 19.5v-15A2.5 2.5 0 0 1 14.5 2z";

    /// <summary>
    /// Возвращает PathData по строковому имени иконки или эмодзи.
    /// </summary>
    public static string ResolvePath(string iconNameOrEmoji)
    {
        if (string.IsNullOrWhiteSpace(iconNameOrEmoji))
            return FileText;

        if (iconNameOrEmoji.Length > 2 &&
            (iconNameOrEmoji[0] == 'M' || iconNameOrEmoji[0] == 'm') &&
            (char.IsDigit(iconNameOrEmoji[1]) || char.IsWhiteSpace(iconNameOrEmoji[1]) || iconNameOrEmoji[1] == '-' || iconNameOrEmoji[1] == '.'))
            return iconNameOrEmoji;

        return iconNameOrEmoji.ToLowerInvariant() switch
        {
            "sliders" or "settings" or "⚙️" or "🛠️" => Sliders,
            "shield" or "security" or "check" or "🛡️" => Shield,
            "camera" or "scan" or "📷" => Camera,
            "image" or "gallery" or "photo" or "🖼️" => Image,
            "folder" or "templates" or "📁" or "📑" => Folder,
            "save" or "disk" or "💾" => Save,
            "plus" or "add" or "➕" => Plus,
            "copy" or "📋" => Copy,
            "calendar" or "date" or "📅" => Calendar,
            "star" or "favorite" or "⭐" or "☆" => Star,
            "starfilled" or "star_filled" => StarFilled,
            "trash" or "delete" or "remove" or "🗑️" => Trash,
            "eye" or "preview" or "👁️" => Eye,
            "sparkles" or "ai" or "magic" or "✨" => Sparkles,
            "brain" or "memory" or "context" or "🧠" => Brain,
            "user" or "profile" or "person" or "👤" => User,
            "bulb" or "idea" or "hint" or "💡" => Bulb,
            "info" or "notice" or "ℹ️" => Info,
            "file" or "doc" or "docx" or "filetext" or "📄" => FileText,
            "check_ok" or "success" or "✓" or "✅" => Check,
            "warning" or "alert" or "⚠️" => AlertTriangle,
            "sun" or "☀️" => Sun,
            "moon" or "🌙" => Moon,
            "pen" or "edit" or "✏️" => Pen,
            "ruler" or "📐" => Ruler,
            "share" or "↗" or "📤" => Share,
            "send" or "paperplane" or "airplane" or "✈️" => Send,
            "maximize" or "expand" or "fullscreen" => Maximize,
            "minimize" or "restore" or "compress" => Minimize,
            "search" or "🔍" => Search,
            "home" => Home,
            "house" => "M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8 M3 10a2 2 0 0 1 .709-1.528l7-5.999a2 2 0 0 1 2.582 0l7 5.999A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z",
            "files" => "M20 7h-3a2 2 0 0 1-2-2V2 M9 18a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h7l4 4v10a2 2 0 0 1-2 2Z M3 7.6v12.8A1.6 1.6 0 0 0 4.6 22h9.8",
            "scan-line" => "M3 7V5a2 2 0 0 1 2-2h2 M17 3h2a2 2 0 0 1 2 2v2 M21 17v2a2 2 0 0 1-2 2h-2 M7 21H5a2 2 0 0 1-2-2v-2 M7 12h10",
            "download" => "M12 15V3 M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5",
            "clipboard-check" => Copy + " M9 14l2 2 4-4",
            "user-round" => "M17 8a5 5 0 1 0-10 0 5 5 0 1 0 10 0 M20 21a8 8 0 0 0-16 0",
            "settings-2" => "M20 7h-9 M14 17H5 M20 17a3 3 0 1 0-6 0 3 3 0 1 0 6 0 M10 7a3 3 0 1 0-6 0 3 3 0 1 0 6 0",
            "chat" => Chat,
            "close" => Close,
            "table" => Table,
            "code" => Code,
            "zoomin" => ZoomIn,
            "zoomout" => ZoomOut,
            "chevrondown" or "chevron_down" => ChevronDown,
            "chevronup" or "chevron_up" => ChevronUp,
            "chevronright" or "chevron_right" => ChevronRight,
            "chevronleft" or "chevron_left" => ChevronLeft,
            "menu" or "hamburger" or "bars" => Menu,
            _ => FileText,
        };
    }

    /// <summary>
    /// Создает векторный элемент Path с заданными параметрами.
    /// </summary>
    public static MauiPath CreatePath(
        string iconOrData,
        double size = 18,
        string? strokeColorResource = "TextPrimary",
        string? fillColorResource = null,
        double strokeThickness = 2.0)
    {
        string pathData = ResolvePath(iconOrData);
        var path = new MauiPath
        {
            Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(pathData)!,
            WidthRequest = size,
            HeightRequest = size,
            Aspect = Stretch.Uniform,
            StrokeThickness = strokeThickness,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };

        if (!string.IsNullOrEmpty(strokeColorResource))
            path.SetDynamicResource(MauiPath.StrokeProperty, strokeColorResource);

        if (!string.IsNullOrEmpty(fillColorResource))
            path.SetDynamicResource(MauiPath.FillProperty, fillColorResource);

        return path;
    }
}
