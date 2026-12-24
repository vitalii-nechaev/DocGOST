using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

class Program : Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 3 && args[0] == "convert")
            {
                if (File.Exists(args[2]))
                    throw new IOException("Файл назначения существует");
                Save(Legacy(args[1]), args[2]);
                return 0;
            }

            if (args.Length == 2 && args[0] == "test")
            {
                Checks.Run(args[1]);
                return 0;
            }

            return AppBuilder.Configure<Program>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "DocGOST2-error.log"), e.ToString());
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    public override void Initialize() => Styles.Add(Editor.CreateTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            var editor = new Editor();
            d.MainWindow = editor;
            bool reporting = false;
            Dispatcher.UIThread.UnhandledException += async (_, e) =>
            {
                if (reporting)
                    return;
                reporting = true;
                e.Handled = true;
                try
                {
                    await editor.Error(e.Exception);
                }
                finally
                {
                    reporting = false;
                }
            };
            if (d.Args is ["smoke", var file])
                editor.Opened += async (_, _) =>
                {
                    try
                    {
                        await editor.Smoke(file);
                        d.Shutdown(0);
                    }
                    catch (Exception e)
                    {
                        Console.Error.WriteLine(e);
                        d.Shutdown(2);
                    }
                };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
