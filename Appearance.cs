using Avalonia.Styling;
using Avalonia.Themes.Fluent;

partial class Editor
{
    static readonly SolidColorBrush CanvasColor = new(), Surface = new(), BodyText = new(),
        Secondary = new(), Edge = new(), ButtonFill = new(), Active = new(), Highlight = new(),
        Tint = new(), Brand = new(), Danger = new();

    public static FluentTheme CreateTheme()
    {
        var theme = new FluentTheme();
        theme.Palettes[ThemeVariant.Dark] = new ColorPaletteResources
        {
            Accent = Color.Parse("#6CB6FA"),
            AltHigh = Color.Parse("#22272E"),
            BaseHigh = Color.Parse("#EDF1F6"),
            ChromeLow = Color.Parse("#22272E"),
            ChromeMedium = Color.Parse("#323B46"),
            ChromeAltLow = Color.Parse("#303844"),
            ChromeHigh = Color.Parse("#485361")
        };
        theme.Palettes[ThemeVariant.Light] = new ColorPaletteResources
        {
            Accent = Color.Parse("#1564B5"),
            BaseHigh = Color.Parse("#203550"),
            AltHigh = Color.Parse("#FFFFFF"),
            ChromeLow = Color.Parse("#F2F5FA")
        };
        return theme;
    }

    void ApplyTheme()
    {
        bool dark = Pref.B("dark");
        var variant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Application.Current.RequestedThemeVariant = variant;
        RequestedThemeVariant = variant;
        void Set(SolidColorBrush brush, string light, string dim) => brush.Color = Color.Parse(dark ? dim : light);
        Set(CanvasColor, "#F1F5FA", "#21252B");
        Set(Surface, "#FFFFFF", "#2B3038");
        Set(BodyText, "#1E344F", "#EBEFF5");
        Set(Secondary, "#536B84", "#B3C2D3");
        Set(Edge, "#D8E2EE", "#424C58");
        Set(ButtonFill, "#EAF0F8", "#363F4B");
        Set(Active, "#155FAF", "#226BB7");
        Set(Highlight, "#D7E8FC", "#445873");
        Set(Tint, "#F6F9FC", "#2E3540");
        Set(Brand, "#12589D", "#8AC6FF");
        Set(Danger, "#AA303E", "#FFADB5");
        Background = CanvasColor;
        Foreground = BodyText;
        recoveryBanner.Background = Highlight;
    }

    static Border PanelCard(Control content, Thickness padding) => new()
    {
        Child = content,
        Padding = padding,
        Background = Surface,
        BorderBrush = Edge,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12)
    };

    static void StyleButton(Button button, bool accent)
    {
        button.Foreground = accent ? Brushes.White : button.Content?.ToString() == "Удалить" ? Danger : BodyText;
        button.BorderThickness = new Thickness(0);
        button.FontWeight = accent ? FontWeight.SemiBold : FontWeight.Medium;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Cursor = new Cursor(StandardCursorType.Hand);
        button.CornerRadius = new CornerRadius(7);
        button.Background = accent ? Active : ButtonFill;
        button.PointerEntered += (_, _) => button.Background = accent ? Brush.Parse("#1878CA") : Highlight;
        button.PointerExited += (_, _) => button.Background = accent ? Active : ButtonFill;
    }
}
