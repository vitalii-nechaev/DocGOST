global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Input;
global using Avalonia.Platform.Storage;
global using Avalonia.Threading;
global using Avalonia.Controls.Primitives;
global using Avalonia.Input.Platform;
global using Avalonia.VisualTree;
using H = Avalonia.Layout.HorizontalAlignment;

partial class Editor : Window
{
    readonly Workspace w = new();
    XElement P => w.Project;

    XElement Pref => w.Preferences;

    int index;
    XElement D => P.Doc(index);

    XElement C => P.Config(index);

    XElement S => P.Child("Settings");

    string[] Keys => index < 2 ? ["section", .. Fields(index, C)] : Fields(index, C);

    StackPanel table = new(), side = new();
    TextBlock status = Label(""), heading = Label("", 21);
    HashSet<XElement> selected = new();
    XElement active;
    int column;

    static TextBlock Label(string s, double size = 14) => new()
    {
        Text = s,
        FontSize = size,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };
    static StackPanel Row(params Control[] items)
    {
        var r = new StackPanel
        {
            Spacing = 6,
            Orientation = Orientation.Horizontal
        };
        foreach (var t in items)
            r.Children.Add(t);
        return r;
    }

    static StackPanel Stack(params Control[] items)
    {
        var r = new StackPanel
        {
            Spacing = 9
        };
        foreach (var t in items)
            r.Children.Add(t);
        return r;
    }

    static ScrollViewer Scroll(Control c) => new()
    {
        Content = c,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    static CheckBox Check(string title, bool check) => new()
    {
        Content = title,
        IsChecked = check
    };
    static ComboBox Select(string[] items, int i) => new()
    {
        ItemsSource = items,
        SelectedIndex = Math.Max(i, 0),
        Background = Surface,
        BorderBrush = Edge,
        Foreground = BodyText,
        MinWidth = 185
    };
    static TextBox Input(string v = "", double width = 260) => new()
    {
        Text = v,
        Background = Surface,
        BorderBrush = Edge,
        Foreground = BodyText,
        Width = width
    };
    static Control Field(string title, Control control)
    {
        var label = Label(title);
        label.Width = 230;
        return Row(label, control);
    }

    static void DockTo(DockPanel panel, Control c, Dock dock)
    {
        DockPanel.SetDock(c, dock);
        panel.Children.Add(c);
    }

    Button Button(string title, Action call, bool accent = false) => Async(title, () =>
    {
        call();
        return Task.CompletedTask;
    }, accent);
    Button Async(string title, Func<Task> call, bool accent = false)
    {
        var b = new Button
        {
            Content = title,
            Padding = new Thickness(10, 7),
            CornerRadius = new CornerRadius(5)
        };
        StyleButton(b, accent);
        b.Click += async (_, _) => await Safe(call);
        return b;
    }

    async Task Safe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e)
        {
            await Error(e);
        }
    }

    public async Task Error(Exception e)
    {
        string code = e is IOException ? "DG-1001" : e is InvalidDataException ? "DG-3001" : e is FormatException ? "DG-2001" : "DG-0001";
        try
        {
            File.AppendAllText(Path.Combine(Workspace.ProfileDir, "errors.log"), DateTime.Now + " " + code + " " + e + Environment.NewLine);
        }
        catch (Exception log)
        {
            status.Text = log.Message;
        }

        await Dialog("Операция остановлена", Stack(Label(code + "    " + e.Message, 16), new Expander { Header = "Подробности", Content = new SelectableTextBlock { Text = e.ToString(), MaxWidth = 600, TextWrapping = TextWrapping.Wrap } }), "Закрыть", 650, 370, false);
    }

    async Task<bool> Dialog(string title, Control content, string ok = "Применить", int width = 650, int height = 640, bool cancel = true)
    {
        var dlg = new Window
        {
            Title = title,
            Icon = Icon,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = CanvasColor,
            Foreground = BodyText,
            Width = width,
            Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            MinWidth = 320,
            MinHeight = 180
        };
        var root = new DockPanel
        {
            Margin = new Thickness(20),
            LastChildFill = true
        };
        DockTo(root, new TextBlock { Text = title, FontSize = 21, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 16) }, Dock.Top);
        var actions = Row(Button(ok, () => dlg.Close(true), true));
        actions.HorizontalAlignment = H.Right;
        actions.Margin = new Thickness(0, 14, 0, 0);
        if (cancel)
            actions.Children.Add(Button("Отмена", () => dlg.Close(false)));
        DockTo(root, actions, Dock.Bottom);
        root.Children.Add(Scroll(content));
        dlg.Content = root;
        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                dlg.Close(false);
        };
        var result = await dlg.ShowDialog<bool>(this);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
        }, DispatcherPriority.Background);
        return result;
    }

    Task<bool> Ask(string msg, string yes = "Продолжить") => Dialog("DocGOST2", Label(msg), yes, 520, 240);
    public Editor()
    {
        Width = 1350;
        Height = 830;
        MinWidth = 880;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ApplyTheme();
        var imagePath = Path.Combine(AppContext.BaseDirectory, "DocGOST2.png");
        Icon = new WindowIcon(imagePath);
        var logo = new Image { Width = 34, Height = 34, Source = new Avalonia.Media.Imaging.Bitmap(imagePath) };
        status.Foreground = Secondary;
        heading.FontWeight = FontWeight.SemiBold;
        var root = new DockPanel
        {
            Margin = new Thickness(16)
        };
        var bar = Row(logo, new TextBlock { Text = "DocGOST2", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brand, Margin = new Thickness(1, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center }, Async("Создать", Create), Async("Открыть", Open), Async("Сохранить", () => Write(false)), Async("Сохранить как…", () => Write(true)), Async("Импорт САПР", LoadBoard), Async("Просмотр", Preview), Async("Экспорт PDF", Export, true), Async("Настройки", Preferences), Async("О программе", About));
        DockTo(root, new ScrollViewer { Content = bar, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 16) }, Dock.Top);
        DockTo(root, recoveryBanner, Dock.Top);
        status.Margin = new Thickness(0, 10, 0, 0);
        DockTo(root, status, Dock.Bottom);
        side.Width = 245;
        side.Spacing = 6;
        var sidebar = PanelCard(Scroll(side), new Thickness(13));
        sidebar.Margin = new Thickness(0, 0, 14, 0);
        DockTo(root, sidebar, Dock.Left);
        var center = new DockPanel();
        DockTo(center, heading, Dock.Top);
        var actions = Row(Button("+ Строка", () => Insert(false), true), Button("Копия", () => Insert(true)), Button("Удалить", Remove), Button("↑", () => Shift(-1)), Button("↓", () => Shift(1)), Button("↶", () => History(true)), Button("↷", () => History(false)), Async("Копировать", Copy), Async("Вставить", Paste), Async("Поиск и замена", Replace));
        DockTo(center, new ScrollViewer { Content = actions, Margin = new Thickness(0, 12, 0, 12), HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }, Dock.Top);
        center.Children.Add(Scroll(table));
        root.Children.Add(PanelCard(center, new Thickness(15)));
        Content = root;
        AddHandler(KeyDownEvent, Shortcut, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(1)
        };
        int ticks = 0;
        timer.Tick += async (_, _) =>
        {
            if (++ticks >= Pref.N("interval", 2))
            {
                ticks = 0;
                if (w.Dirty)
                    await Safe(() =>
                    {
                        if (!w.Autosave())
                            return Task.CompletedTask;
                        recoveryBanner.IsVisible = false;
                        status.Text = "Автосохранение   " + DateTime.Now.ToShortTimeString();
                        return Task.CompletedTask;
                    });
            }
        };
        timer.Start();
        bool allow = false;
        Closing += async (_, e) =>
        {
            if (!allow && w.Dirty)
            {
                e.Cancel = true;
                if (await Ask("Закрыть проект без сохранения?", "Закрыть"))
                {
                    timer.Stop();
                    w.FinishSession();
                    allow = true;
                    Close();
                }
            }
        };
        Closed += (_, _) => { timer.Stop(); if (!allow) w.FinishSession(); };
        Opened += async (_, _) => await Safe(async () =>
        {
            if (w.InitWarning != "")
                await Ask(w.InitWarning);
            if (Environment.GetCommandLineArgs().ElementAtOrDefault(1) != "smoke")
                await Recover();
        });
        Refresh();
    }


    const int BatchSize = 32;
    int offset;
    XElement displayed;
    void Page(int delta)
    {
        offset += delta * BatchSize;
        Refresh();
    }

    void Refresh()
    {
        if (w.PendingCopy == null)
            recoveryBanner.IsVisible = false;
        active = null;
        selected.Clear();
        column = 0;
        Title = $"DocGOST2 {ProductVersion}   /   " + (w.FileName == "" ? "Новый проект" : w.FileName);
        heading.Text = Names[index];
        side.Children.Clear();
        void Add(Control t)
        {
            if (t is Button b)
            {
                b.HorizontalAlignment = H.Stretch;
                b.HorizontalContentAlignment = H.Left;
                b.Padding = new Thickness(13, 8);
            }
            if (t is TextBlock label && label.FontSize == 12)
            {
                label.FontWeight = FontWeight.SemiBold;
                label.Foreground = Secondary;
                label.Margin = new Thickness(3, 5, 0, 5);
            }
            side.Children.Add(t);
        }
        Add(Label("ДОКУМЕНТЫ    /    PDF", 12));
        for (int j = 0; j < 5; j++)
        {
            int k = j;
            var cfg = P.Config(k);
            var b = Check("", cfg.B("exportEnabled", true));
            b.MinWidth = 25;
            ToolTip.SetTip(b, "Включить документ в экспорт PDF");
            b.IsCheckedChanged += (_, _) =>
            {
                w.Snapshot();
                cfg.SetAttributeValue("exportEnabled", b.IsChecked);
            };
            var sel = Button(new[] { "Спецификация", "Спецификация ПП", "ПЭ3   Элементы", "ВП   Покупные", "ВН   Носители" }[k], () =>
            {
                index = k;
                Refresh();
            }, index == k);
            sel.Width = 207;
            sel.HorizontalContentAlignment = H.Left;
            sel.Padding = new Thickness(12, 9);
            Add(Row(b, sel));
        }

        Add(new Separator());
        Add(Async("Основная надпись", StampDialog));
        Add(Async("Параметры листов", PageSettings));
        Add(Async("Шрифты и переносы", Fonts));
        if (index < 2)
            Add(Async("Примечания", Notes));
        Add(new Separator());
        Add(Label("ИСПОЛНЕНИЕ", 12));
        Add(Label(P.A("variant", "Основное"), 16));
        foreach (var v in P.Element("Variants")?.Elements("Project").ToList() ?? [])
            Add(Button(v.A("variant"), () =>
            {
                w.Snapshot();
                w.Switch(v);
                Refresh();
            }));
        Add(Async("+ Исполнение", CloneVariant));
        Add(Async("Профили импорта", Profiles));
        var keys = Keys;
        table.Children.Clear();
        double Size(string k) => k switch
        {
            "name" => 223,
            "section" => 155,
            "designation" => 153,
            "position" or "format" or "zone" or "quantity" => 62,
            _ => 120
        };
        var head = Row();
        head.Spacing = 1;
        head.Background = ButtonFill;
        var all = Check("№", false);
        all.Width = 62;
        head.Children.Add(all);
        foreach (var key in keys)
        {
            var t = Label(Labels[key], 13);
            t.Width = Size(key);
            t.FontWeight = FontWeight.SemiBold;
            t.Foreground = Secondary;
            head.Children.Add(t);
        }

        table.Children.Add(head);
        var boxes = new List<CheckBox>();
        all.IsCheckedChanged += (_, _) =>
        {
            foreach (var b in boxes)
                b.IsChecked = all.IsChecked;
        };
        if (displayed != D)
        {
            displayed = D;
            offset = 0;
        }

        int count = D.Elements("Row").Count();
        offset = Math.Clamp(offset, 0, Math.Max(0, (count - 1) / BatchSize * BatchSize));
        if (count > BatchSize)
        {
            var back = Button("←", () => Page(-1));
            var forward = Button("→", () => Page(1));
            back.IsEnabled = offset > 0;
            forward.IsEnabled = offset + BatchSize < count;
            table.Children.Insert(0, Row(back, Label($"{offset + 1}–{Math.Min(count, offset + BatchSize)} из {count}"), forward));
        }

        int n = offset;
        var rows = D.Elements("Row").Skip(offset).Take(BatchSize).ToList();
        foreach (var r in rows)
        {
            var line = Row();
            line.Spacing = 1;
            var num = Check((++n).ToString(), false);
            num.Width = 62;
            boxes.Add(num);
            num.IsCheckedChanged += (_, _) =>
            {
                if (num.IsChecked == true)
                    selected.Add(r);
                else
                    selected.Remove(r);
            };
            line.Children.Add(num);
            num.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (e.GetCurrentPoint(num).Properties.IsLeftButtonPressed)
                    drag = r;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            num.PointerMoved += (_, e) =>
            {
                if (e.GetCurrentPoint(num).Properties.IsLeftButtonPressed)
                    drag = r;
            };
            num.AddHandler(PointerReleasedEvent, (_, e) =>
            {
                if (drag == null)
                    return;
                var at = boxes.FirstOrDefault(b => new Rect(b.Bounds.Size).Contains(e.GetPosition(b)));
                var pos = boxes.IndexOf(at);
                if (pos >= 0 && rows[pos] != drag)
                {
                    w.Snapshot();
                    drag.Remove();
                    rows[pos].AddBeforeSelf(drag);
                    Refresh();
                }

                drag = null;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            foreach (var key in keys)
            {
                if (key == "section")
                {
                    var section = Select(Sections, r.N("section"));
                    section.MinWidth = 0;
                    section.VerticalAlignment = VerticalAlignment.Stretch;
                    section.VerticalContentAlignment = VerticalAlignment.Center;
                    section.CornerRadius = new CornerRadius(0);
                    section.BorderThickness = new Thickness(0, 0, 1, 1);
                    section.Background = n % 2 == 0 ? Tint : Surface;
                    section.Width = Size(key);
                    section.SelectionChanged += (_, _) =>
                    {
                        if (section.SelectedIndex >= 0 && section.SelectedIndex != r.N("section"))
                        {
                            w.Snapshot();
                            r.SetAttributeValue(key, section.SelectedIndex);
                            r.SetAttributeValue("edited", true);
                        }
                    };
                    line.Children.Add(section);
                    continue;
                }

                var cell = Input(r.A(key), Size(key));
                cell.CornerRadius = new CornerRadius(1);
                cell.VerticalAlignment = VerticalAlignment.Stretch;
                cell.VerticalContentAlignment = VerticalAlignment.Center;
                cell.TextWrapping = TextWrapping.Wrap;
                cell.Padding = new Thickness(5, 6);
                cell.BorderThickness = new Thickness(0, 0, 1, 1);
                cell.BorderBrush = Edge;
                cell.Background = n % 2 == 0 ? Tint : Surface;
                cell.Foreground = BodyText;
                bool first = true;
                cell.GotFocus += (_, _) =>
                {
                    active = r;
                    column = Array.IndexOf(keys, key);
                    first = true;
                };
                cell.PropertyChanged += (_, change) =>
                {
                    if (change.Property != TextBox.TextProperty)
                        return;
                    if (cell.Text == r.A(key))
                        return;
                    if (first)
                        w.Snapshot();
                    first = false;
                    r.SetAttributeValue(key, cell.Text);
                    r.SetAttributeValue("edited", true);
                };
                cell.LostFocus += (_, _) =>
                {
                    if (key == "designation" && cell.Text != Code(cell.Text ?? ""))
                        cell.Text = Code(cell.Text ?? "");
                };
                line.Children.Add(cell);
            }

            line.ContextMenu = new ContextMenu
            {
                ItemsSource = new[]
                {
                    Menu("Дублировать", () =>
                    {
                        active = r;
                        Insert(true);
                    }),
                    Menu("Удалить", () =>
                    {
                        active = r;
                        Remove();
                    }),
                    Menu("Подчеркнуть / снять", () =>
                    {
                        w.Snapshot();
                        r.SetAttributeValue("underlined", !r.B("underlined"));
                        Refresh();
                    })
                }
            };
            table.Children.Add(line);
        }

        if (n == 0)
            table.Children.Add(Label("Добавьте строку или импортируйте проект KiCad / Altium.", 15));
        status.Text = $"Строк: {count}     •     Ctrl+S  сохранить     •     Ctrl+Z / Y  отмена и повтор     •     Ctrl+F  поиск     •     Отметьте строки для групповых действий";
    }

    XElement drag;
    MenuItem Menu(string label, Action action)
    {
        var m = new MenuItem
        {
            Header = label
        };
        m.Click += (_, _) => action();
        return m;
    }

    List<XElement> Selection() => D.Elements("Row").Where(e => selected.Count > 0 ? selected.Contains(e) : e == active).ToList();
    void History(bool back)
    {
        w.Move(back);
        Refresh();
    }

    void Insert(bool copy)
    {
        var list = Selection();
        if (copy && list.Count == 0)
            return;
        w.Snapshot();
        var after = list.LastOrDefault();
        foreach (var src in copy ? list : new List<XElement>
        {
            new XElement("Row", new XAttribute("section", after.A("section", "1")))
        }

        )
        {
            var r = new XElement(src);
            r.Attribute("origin")?.Remove();
            r.Attribute("baseline")?.Remove();
            if (after == null)
                D.Add(r);
            else
                after.AddAfterSelf(r);
            after = r;
        }

        if (after != null)
            offset = after.ElementsBeforeSelf("Row").Count() / BatchSize * BatchSize;
        Refresh();
    }

    void Remove()
    {
        var list = Selection();
        if (list.Count == 0)
            return;
        w.Snapshot();
        list.Remove();
        Refresh();
    }

    void Shift(int delta)
    {
        var rows = Selection();
        if (rows.Count == 0)
            return;
        w.Snapshot();
        if (delta > 0)
            rows.Reverse();
        foreach (var r in rows)
        {
            var next = delta > 0 ? r.ElementsAfterSelf("Row").FirstOrDefault() : r.ElementsBeforeSelf("Row").LastOrDefault();
            if (next == null || rows.Contains(next))
                continue;
            r.Remove();
            if (delta > 0)
                next.AddAfterSelf(r);
            else
                next.AddBeforeSelf(r);
        }

        Refresh();
    }

    async Task Copy()
    {
        var rows = Selection();
        if (rows.Count > 0)
            await Clipboard.SetTextAsync(string.Join("\n", rows.Select(r => string.Join("\t", Keys.Select(k => r.A(k))))));
    }

    async Task Paste()
    {
        var value = await Clipboard.TryGetTextAsync();
        if (string.IsNullOrEmpty(value))
            return;
        if (!value.Contains('\t') && !value.Contains('\n') && FocusManager.GetFocusedElement() is TextBox edit)
        {
            edit.SelectedText = value;
            return;
        }

        var lines = value.TrimEnd('\r', '\n').Replace("\r", "").Split('\n').Select(l => l.Split('\t')).ToArray();
        var keys = Keys;
        int start = active == null || lines[0].Length == keys.Length ? 0 : column;
        if (lines.Any(a => a.Length + start > keys.Length))
            throw new FormatException("Слишком много столбцов");
        w.Snapshot();
        var r = active;
        foreach (var line in lines)
        {
            if (r == null)
            {
                r = new XElement("Row");
                D.Add(r);
            }

            for (int j = 0; j < line.Length; j++)
                r.SetAttributeValue(keys[start + j], line[j]);
            r.SetAttributeValue("edited", true);
            r = r.ElementsAfterSelf("Row").FirstOrDefault();
        }

        Refresh();
    }

    async Task Replace()
    {
        var a = Input();
        var b = Input();
        var info = Label("");
        a.TextChanged += (_, _) => info.Text = a.Text == "" ? "" : "Совпадений в полях: " + D.Elements("Row").Attributes().Count(x => Keys.Contains(x.Name.LocalName) && x.Value.Contains(a.Text));
        if (await Dialog("Поиск и замена", Stack(Field("Найти", a), Field("Заменить на", b), info), "Заменить все", 580, 310) && a.Text != "")
        {
            w.Snapshot();
            foreach (var x in D.Elements("Row").Attributes().Where(x => Keys.Contains(x.Name.LocalName) && x.Value.Contains(a.Text)).ToArray())
            {
                x.Value = x.Value.Replace(a.Text, b.Text);
                x.Parent.SetAttributeValue("edited", true);
            }

            Refresh();
        }
    }

    async void Shortcut(object sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            return;
        Func<Task> command = e.Key switch
        {
            Key.S => () => Write(false),
            Key.O => Open,
            Key.F => Replace,
            Key.Z => () =>
            {
                History(true);
                return Task.CompletedTask;
            }
            ,
            Key.Y => () =>
            {
                History(false);
                return Task.CompletedTask;
            }
            ,
            Key.C when selected.Count > 0 => Copy,
            Key.V => Paste,
            _ => null
        };
        if (command != null)
        {
            e.Handled = true;
            await Safe(command);
        }
    }
}
