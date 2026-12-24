partial class Editor
{
    async Task<string> Pick(string title, params string[] patterns)
    {
        var res = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns }, FilePickerFileTypes.All]
        });
        return res.FirstOrDefault()?.TryGetLocalPath();
    }

    async Task<string> Destination(string name, string ext)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = name,
            DefaultExtension = ext,
            ShowOverwritePrompt = true
        });
        return file?.TryGetLocalPath();
    }

    async Task<bool> Leave() => !w.Dirty || await Ask("Есть несохранённые изменения. Продолжить без сохранения?");
    async Task Create()
    {
        if (await Leave())
        {
            w.Reset(w.Blank(), "");
            index = 0;
            Refresh();
        }
    }

    readonly Border recoveryBanner = new() { IsVisible = false, Padding = new Thickness(12, 7), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 12) };

    Task Recover()
    {
        recoveryBanner.IsVisible = w.CanRestore();
        if (recoveryBanner.IsVisible)
        {
            var date = File.GetLastWriteTime(w.Recovery);
            recoveryBanner.Child = Row(Label($"Несохранённая копия от {date:g}"),
                Async("Восстановить", async () =>
                {
                    if (!await Leave())
                        return;
                    w.Restore();
                    index = 0;
                    Refresh();
                    status.Text = "Копия восстановлена. Сохраните проект, чтобы оставить изменения.";
                }, true),
                Button("Скрыть", () => { w.HideCopy(); recoveryBanner.IsVisible = false; status.Text = "Автокопия доступна через «Открыть»   " + w.Recovery; }));
        }
        return Task.CompletedTask;
    }

    bool opening;
    async Task Open()
    {
        if (opening)
            return;
        opening = true;
        try
        {
            var file = await Pick("Проект DocGOST2", "*.DocGOST", "*.docGOST", "*.autosave");
            if (file != null && await Leave())
                await OpenPath(file);
        }
        finally
        {
            opening = false;
        }
    }

    async Task OpenPath(string file)
    {
        status.Text = "Чтение проекта…";
        // Complete the native picker callback before showing another modal window.
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
        }, DispatcherPriority.Background);
        var (project, legacy) = await Task.Run(() =>
        {
            using var input = File.OpenRead(file);
            return (Read(file), input.ReadByte() == 83);
        });
        if (legacy)
        {
            if (!await Ask("Создать рядом отдельную XML-копию? Исходный проект останется без изменений.", "Создать копию"))
            {
                status.Text = "Открытие отменено";
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
            }, DispatcherPriority.Background);
            var stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)), Path.GetFileNameWithoutExtension(file));
            file = await Task.Run(() =>
            {
                var target = stem + ".v2.DocGOST";
                for (int n = 2; File.Exists(target); n++)
                    target = stem + ".v2-" + n + ".DocGOST";
                Save(project, target, createOnly: true);
                return target;
            });
        }

        bool recoveryFile = file.EndsWith(".autosave", StringComparison.OrdinalIgnoreCase);
        w.Reset(project, recoveryFile ? "" : file);
        if (recoveryFile)
            w.Saved = "";
        index = 0;
        Refresh();
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
        }, DispatcherPriority.Background);
        Activate();
        Focus();
        if (recoveryFile)
            status.Text = "Открыта автокопия. Сохраните её под новым именем.";
        else if (legacy)
            status.Text = "Открыта копия   " + file;
        else
            await Recover();
    }

    async Task Write(bool change)
    {
        var target = w.FileName;
        if (change || string.IsNullOrEmpty(target))
        {
            var suggestedName = string.IsNullOrEmpty(target) ? "Проект.DocGOST" : Path.GetFileName(target);
            target = await Destination(suggestedName, "DocGOST");
        }
        if (target == null)
            return;
        w.Write(target);
        recoveryBanner.IsVisible = false;
        Title = $"DocGOST2 {ProductVersion}   /   " + target;
        status.Text = "Сохранено   " + target;
    }

    XElement Profile => Pref.Find("Profile", "name", Pref.A("profile", "Основной"));

    async Task Profiles()
    {
        var current = new XElement(Profile);
        var name = Input(current.A("name"));
        var list = Select(Pref.Elements("Profile").Select(e => e.A("name")).ToArray(), Pref.Elements("Profile").ToList().IndexOf(Profile));
        var dnp = Check("Включать исключённые компоненты", false);
        var box = Stack(Field("Выбрать", list), Field("Имя профиля", name), Label("Поля в порядке приоритета, через запятую"), dnp);
        string[] labels = ["Обозначение компонента", "Наименование", "Производитель", "Примечание", "Номер изделия", "Название изделия", "Номер платы", "Название платы", "Документ на поставку"];
        int j = 0;
        var edits = new Dictionary<string, TextBox>();
        foreach (var (k, v) in Import.Defaults)
        {
            var t = Input(v, 330);
            edits[k] = t;
            box.Children.Add(Field(labels[j++], t));
        }

        void ShowProfile(XElement e)
        {
            dnp.IsChecked = e.B("includeDnp");
            name.Text = e.A("name");
            foreach (var (k, t) in edits)
                t.Text = e.A(k, Import.Defaults[k]);
        }

        XElement Collect()
        {
            var x = new XElement("Profile", new XAttribute("name", name.Text.Trim()), new XAttribute("includeDnp", dnp.IsChecked == true));
            foreach (var (k, t) in edits)
                x.SetAttributeValue(k, t.Text);
            return x;
        }

        ShowProfile(current);
        list.SelectionChanged += (_, _) => ShowProfile(Pref.Find("Profile", "name", list.SelectedItem.ToString()));
        box.Children.Add(Row(Async("Загрузить XML", async () =>
        {
            var path = await Pick("Профиль", "*.xml");
            if (path != null)
                ShowProfile(XElement.Load(path));
        }), Async("Экспорт XML", async () =>
        {
            var path = await Destination("profile.xml", "xml");
            if (path != null)
                Save(Collect(), path, true);
        })));
        if (await Dialog("Профили импорта", box, "Применить", 700, 680))
        {
            var x = Collect();
            if (x.A("name") == "")
                throw new FormatException("Введите имя профиля");
            Pref.SetAttributeValue("profile", x.A("name"));
            Profile.ReplaceWith(x);
            w.SavePrefs();
        }
    }

    async Task LoadBoard()
    {
        var file = await Pick("KiCad / Altium", "*.kicad_pro", "*.PrjPcb", "*.prjpcb");
        if (file == null)
            return;
        var defaultProfile = file.EndsWith(".PrjPcb", StringComparison.OrdinalIgnoreCase) ? "Altium" : "KiCad";
        XElement selectedProfile;
        if (Pref.Attribute("profile") == null)
            selectedProfile = Pref.Find("Profile", "name", defaultProfile);
        else
            selectedProfile = Profile;

        var profile = new XElement(selectedProfile);
        var prefs = new XElement(Pref);
        status.Text = "Чтение проекта…";
        var source = await Task.Run(() => Import.Scan(file));
        XElement mapping = null;
        if (file.EndsWith(".kicad_pro", StringComparison.OrdinalIgnoreCase))
        {
            mapping = await ChooseBom(source, profile);
            if (mapping == null)
            {
                status.Text = "Импорт отменён";
                return;
            }
        }
        var options = await ChooseImportOptions(source, profile);
        if (options == null)
        {
            status.Text = "Импорт отменён";
            return;
        }
        var projects = await Task.Run(() => Import.Build(source, profile, prefs, mapping, options));
        if (Pref.Element("Settings") is { } defaults)
            foreach (var imported in projects)
            {
                var old = imported.Child("Settings");
                var cfg = new XElement(defaults);
                foreach (var key in new[]
                {
                    "AltiumVariant",
                    "IsPcbMultilayer"
                }

                )
                    cfg.SetElementValue(key, old.Element(key)?.Value);
                old.ReplaceWith(cfg);
                Import.SetBoardType(imported, cfg.Element("IsPcbMultilayer")?.Value);
            }

        var incoming = projects.FirstOrDefault(e => e.A("variant") == P.A("variant", "Основное")) ?? projects.First();
        var mode = Select(["Обновить текущее исполнение", "Создать новый проект"], P.Element("Parts") != null ? 0 : 1);
        var diff = Import.Diff(P, incoming).ToArray();
        var box = Stack(Label("Исполнений: " + projects.Count + "     Компонентов: " + incoming.Child("Parts").Elements().Count() + "     Изменений: " + diff.Length), mode, Label("При обновлении отметьте нужные изменения. Строки с ручными правками по умолчанию исключены."));
        var checks = diff.Select(d => Check((d.Conflict ? "Конфликт   " : "") + d.Description, !d.Conflict)).ToArray();
        foreach (var check in checks)
            box.Children.Add(check);
        if (!await Dialog("Импорт • " + incoming.A("variant"), box, "Импортировать", 840, 670))
            return;
        if (mode.SelectedIndex == 0 && P.Element("Parts") == null && P.Descendants("Row").Any() && !await Ask("В проекте отсутствуют идентификаторы импорта. Будут добавлены новые строки. Возможны дубликаты."))
            return;
        if (mode.SelectedIndex == 1)
        {
            if (!await Leave())
                return;
            w.AddVariants(projects);
            index = 0;
        }
        else
        {
            w.Snapshot();
            for (int j = 0; j < diff.Length; j++)
                if (checks[j].IsChecked == true)
                    diff[j].Apply();
            P.Child("Parts").ReplaceWith(new XElement(incoming.Child("Parts")));
            P.Child("ImportOptions").ReplaceWith(new XElement(options));
            Import.SetBoardType(P, incoming.Child("Settings").Element("IsPcbMultilayer")?.Value);
            if (mapping != null)
                P.Child("KiCadBom").ReplaceWith(new XElement(mapping));
        }

        Refresh();
    }

    async Task Preview()
    {
        using var layout = new Layout(new XElement(P), index);
        layout.Plan();
        var image = new Image
        {
            Height = 490,
            Stretch = Stretch.Uniform
        };
        var msg = Label("");
        int page = 0;
        void Draw()
        {
            var data = layout.Preview(page);
            (image.Source as IDisposable)?.Dispose();
            image.Source = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(data));
            msg.Text = $"Лист {page + 1} из {layout.Count}";
        }

        Draw();
        var bar = Row(Button("←", () =>
        {
            if (page > 0)
            {
                page--;
                Draw();
            }
        }), msg, Button("→", () =>
        {
            if (page + 1 < layout.Count)
            {
                page++;
                Draw();
            }
        }), Button("−", () => image.Height = Math.Max(200, image.Height - 100)), Button("+", () => image.Height += 100));
        await Dialog("Просмотр • " + Names[index], Stack(bar, image), "Закрыть", 870, 710, false);
        (image.Source as IDisposable)?.Dispose();
    }

    static string Clean(string value)
    {
        var safe = string.Concat(value.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim(' ', '.');
        if (safe.Length == 0)
            throw new FormatException("Пустое имя PDF");
        return safe;
    }

    async Task Export()
    {
        var mode = Select(["Отдельные PDF", "Единый PDF", "Оба варианта"], S.N("mode"));
        var pattern = Input(S.A("pattern", "{номер} {тип}"), 320);
        if (!await Dialog("Экспорт PDF", Stack(Field("Режим", mode), Field("Имя файла", pattern), Label("{номер}   {тип}   {название}   {исполнение}"), Label("Экспортируются отмеченные документы текущего исполнения.")), "Проверить", 660, 335))
            return;
        w.Snapshot();
        S.SetAttributeValue("mode", mode.SelectedIndex);
        S.SetAttributeValue("pattern", pattern.Text);
        var files = new List<(string name, byte[] bytes)>();
        var warnings = new List<string>();
        var outputs = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var snapshot = new XElement(P);
        var template = pattern.Text;
        int exportMode = mode.SelectedIndex;
        status.Text = "Формирование PDF…";
        await Task.Run(() =>
        {
            for (int j = 0; j < 5; j++)
            {
                if (!snapshot.Config(j).B("exportEnabled", true))
                    continue;
                using var layout = new Layout(snapshot, j);
                layout.Plan();
                var data = layout.Render();
                files.Add((Names[j], data));
                warnings.AddRange(layout.Warnings.Distinct().Select(t => Names[j] + " • " + t));
                var name = template.Replace("{номер}", Code(layout.G("2"))).Replace("{тип}", Names[j]).Replace("{название}", layout.G("1a")).Replace("{исполнение}", snapshot.A("variant", "Основное"));
                if (exportMode != 1 && !outputs.TryAdd(Clean(name) + ".pdf", data))
                    throw new FormatException("Имена файлов совпадают. Добавьте {тип}.");
            }

            if (files.Count == 0)
                throw new InvalidDataException("Выберите документы для экспорта");
            if (exportMode != 0)
                outputs.Add("Комплект " + Clean(snapshot.A("variant", "Основное")) + ".pdf", Layout.Combine(files));
        });
        status.Text = "PDF сформированы";
        if (warnings.Count > 0 && !await Dialog("Предупреждения", Label(string.Join("\n", warnings.Distinct())), "Продолжить", 710, 440))
            return;
        var path = (await StorageProvider.OpenFolderPickerAsync(new()
        {
            Title = "Папка экспорта"
        })).FirstOrDefault()?.TryGetLocalPath();
        if (path == null)
            return;
        if (outputs.Keys.Any(k => File.Exists(Path.Combine(path, k))) && !await Ask("Заменить существующие PDF с такими же именами?", "Заменить"))
            return;
        foreach (var (k, bytes) in outputs)
        {
            var file = Path.Combine(path, k);
            var temp = file + Guid.NewGuid() + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temp, bytes);
                File.Move(temp, file, true);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        status.Text = "Сохранено файлов: " + outputs.Count + "    " + path;
    }
}
