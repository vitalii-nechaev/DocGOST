using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;

partial class Editor
{
    internal static string ProductVersion
    {
        get;
    } =
        typeof(Editor).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    static readonly string Author = "@" + typeof(Editor).Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()!.Company.TrimStart('@');
    static readonly string ForkAddress = typeof(Editor).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(item => item.Key == "ForkUrl")?.Value?.Trim() ?? "";
    static readonly Uri OriginalProject = new("https://github.com/vitalii-nechaev/DocGOST");

    async Task About()
    {
        var dialog = new Window
        {
            Title = "О программе",
            Icon = Icon,
            Width = 564,
            Height = 518,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = CanvasColor,
            Foreground = BodyText,
            RequestedThemeVariant = RequestedThemeVariant
        };

        TextBlock Text(string value, double size, IBrush color, bool bold = false) => new()
        {
            Text = value,
            FontSize = size,
            Foreground = color,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center
        };

        using var bitmap = new Bitmap(Path.Combine(AppContext.BaseDirectory, "DocGOST2.png"));
        var logo = new Image { Source = bitmap, Width = 62, Height = 62 };
        var version = new Border
        {
            Background = Highlight,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(11, 5),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(9, 2, 0, 0),
            Child = Text("Версия " + ProductVersion, 13, Brand, true)
        };
        var nickname = Text(Author, 15, Brand, true);
        nickname.Margin = new Thickness(6, 0, 0, 0);
        var title = Row(Text("DocGOST2", 30, BodyText, true), version, nickname);
        var identity = Stack(title, Text("Документация по ЕСКД для KiCad и Altium Designer", 14, Secondary));
        identity.Spacing = 3;
        var header = Row(logo, identity);
        header.Spacing = 16;

        var feedback = Text("", 12, Secondary);
        Button Link(string label, Uri address)
        {
            var link = new Button
            {
                Content = label,
                Foreground = Brand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0, 3),
                Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalAlignment = HorizontalAlignment.Left,
                FontWeight = FontWeight.SemiBold
            };
            link.Click += async (_, _) =>
            {
                try
                {
                    if (!await dialog.Launcher.LaunchUriAsync(address))
                        feedback.Text = "Браузер недоступен";
                }
                catch (Exception e) { feedback.Text = "Ошибка открытия"; ToolTip.SetTip(feedback, e.Message); }
            };
            return link;
        }
        var repository = Link("Репозиторий · onixkst/DocGOST2", new Uri(ForkAddress));
        identity.Children.Add(repository);
        var origin = Stack(Text("Форк проекта Виталия Нечаева", 15, BodyText, true),
            Link("github.com/vitalii-nechaev/DocGOST  ↗", OriginalProject));
        origin.Spacing = 2;
        var author = new DockPanel();
        DockTo(author, Text("GNU AGPL v3", 13, Secondary, true), Dock.Right);
        author.Children.Add(origin);

        (string Name, string License)[] packages =
        [
            ("Avalonia UI", "MIT"), ("SkiaSharp", "MIT"),
            ("PDFsharp", "MIT"), ("Microsoft.Data.Sqlite", "MIT"),
            ("SQLitePCLRaw", "Apache 2.0"), ("OpenMcdf", "MPL 2.0")
        ];
        var libs = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,32,*"),
            RowDefinitions = new RowDefinitions("34,34,34")
        };
        for (int i = 0; i < packages.Length; i++)
        {
            var (name, license) = packages[i];
            var row = new DockPanel();
            DockTo(row, Text(license, 12, Secondary), Dock.Right);
            row.Children.Add(Text(name, 14, BodyText));
            Grid.SetRow(row, i / 2);
            Grid.SetColumn(row, 2 * (i % 2));
            libs.Children.Add(row);
        }
        var libraryCard = Stack(Text("Библиотеки и лицензии", 16, BodyText, true), libs);
        string runtime = RuntimeInformation.FrameworkDescription + "   ·   " +
            RuntimeInformation.RuntimeIdentifier;
        var copy = new Button { Content = "Копировать сведения", Padding = new Thickness(14, 9) };
        StyleButton(copy, false);
        copy.Click += async (_, _) =>
        {
            try
            {
                var details = string.Join(Environment.NewLine, packages.Select(p => $"{p.Name} — {p.License}"));
                await dialog.Clipboard.SetTextAsync($"DocGOST2 {ProductVersion}  {Author}\n{runtime}\n{RuntimeInformation.OSDescription}\nGNU AGPL v3\n{ForkAddress}\nОригинал — {OriginalProject}\n{details}");
                feedback.Text = "Скопировано";
            }
            catch (Exception e) { feedback.Text = "Ошибка копирования"; ToolTip.SetTip(feedback, e.Message); }
        };
        var close = new Button { Content = "Закрыть", MinWidth = 100, Padding = new Thickness(16, 9) };
        StyleButton(close, true);
        close.Click += (_, _) => dialog.Close();
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        var footer = new DockPanel();
        DockTo(footer, close, Dock.Right);
        footer.Children.Add(Row(copy, feedback));
        var container = new DockPanel { Margin = new Thickness(24) };
        DockTo(container, footer, Dock.Bottom);
        var content = Stack(header, PanelCard(libraryCard, new Thickness(17, 14)),
            PanelCard(author, new Thickness(17, 12)), Text("Среда выполнения    " + runtime, 13, Secondary));
        content.Spacing = 18;
        container.Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        dialog.Content = container;
        await dialog.ShowDialog(this);
    }
}
