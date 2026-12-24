partial class Editor
{
    static int Number(TextBox t, int min = 0, int max = 10000)
    {
        if (!int.TryParse(t.Text, out var n) || n < min || n > max)
            throw new FormatException($"Введите целое число от {min} до {max}");
        return n;
    }

    static double Mm(TextBox t, double min = 0, double max = 30)
    {
        var n = Num(t.Text, -1);
        if (n < min || n > max)
            throw new FormatException($"Введите размер от {min} до {max} мм");
        return n;
    }

    async Task Notes()
    {
        var box = Input(string.Join("\n", D.Elements("Note").Select(e => e.Value)), 535);
        box.Height = 300;
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        if (await Dialog("Примечания", Stack(Label("Каждая строка — новое примечание. Нумерация автоматическая."), box), "Сохранить", 620, 500))
        {
            w.Snapshot();
            D.Elements("Note").Remove();
            foreach (var t in box.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                D.Add(new XElement("Note", t));
        }
    }

    async Task CloneVariant()
    {
        var name = Input();
        if (!await Dialog("Новое исполнение", Field("Имя копии", name), "Создать", 600, 230) || string.IsNullOrWhiteSpace(name.Text))
            return;
        if (P.DescendantsAndSelf("Project").Any(x => x.A("variant", "Основное") == name.Text))
            throw new FormatException("Исполнение уже существует");
        w.Snapshot();
        var x = new XElement(P);
        x.Element("Variants")?.Remove();
        x.SetAttributeValue("variant", name.Text);
        P.Child("Variants").Add(x);
        w.Switch(x);
        Refresh();
    }

    async Task StampDialog()
    {
        var x = new XElement(P);
        var sync = Check("Перенести общие реквизиты в остальные документы", false);
        var info = Label("");
        var box = Stack(sync, info);
        var edits = new Dictionary<string, TextBox>();
        string[] graphs = ["1a", "1b", "2", "9", "4a", "4b", "4c", "10", "11a", "11b", "11c", "11d", "11e", "14a", "15a", "16a", "19", "21", "22", "24", "25", "27", "28", "29", "30"];
        string[] labels = ["Наименование", "Вид документа", "Обозначение", "Организация", "Литера 1", "Литера 2", "Литера 3", "Должность", "Разработал", "Проверил", "Доп. подпись", "Нормоконтроль", "Утвердил", "Изменение", "Лист", "№ документа", "Инв. № подлинника", "Взамен инв. №", "Инв. № дубл.", "Справочный №", "Первое применение", "Знак заказчика", "Решение", "Решение", "Дополнительная графа"];
        for (int j = 0; j < graphs.Length; j++)
        {
            var g = graphs[j];
            var ed = Input(x.Graph(index, g).A("value"), 340);
            edits[g] = ed;
            box.Children.Add(Field(g + "   " + labels[j], ed));
        }

        void Validate()
        {
            try
            {
                x.Graph(index, "1a").SetAttributeValue("value", edits["1a"].Text);
                using var l = new Layout(x, index);
                info.Text = "Строк в графе 1а: " + l.Title().Length;
                info.Foreground = Brushes.SeaGreen;
            }
            catch (Exception e)
            {
                info.Text = e.Message;
                info.Foreground = Brushes.IndianRed;
            }
        }

        edits["1a"].TextChanged += (_, _) => Validate();
        Validate();
        if (!await Dialog("Основная надпись", box, "Сохранить", 690, 690))
            return;
        w.Snapshot();
        foreach (var (g, ed) in edits)
        {
            var v = g == "2" ? Code(ed.Text) : ed.Text;
            P.Graph(index, g).SetAttributeValue("value", v);
            if (g == "2" && (index == 0 || (sync.IsChecked == true && index != 1)))
            {
                var number = v;
                if (Codes[index] != "" && number.EndsWith(Codes[index]))
                    number = number[..^Codes[index].Length];
                foreach (var drawing in P.Doc(0).Elements("Row").Where(r => r.A("origin") == "AssemblyDrawing" && !r.B("edited")).ToList())
                    drawing.ReplaceWith(Import.AssemblyDrawing(number));
            }
            if (sync.IsChecked == true)
                for (int j = 0; j < 5; j++)
                {
                    if (j == index || g == "1b" || g is "2" or "1a" && (j == 1 || index == 1))
                        continue;
                    var num = v;
                    if (g == "2" && Codes[index] != "" && v.EndsWith(Codes[index]))
                        num = v[..^Codes[index].Length];
                    P.Graph(j, g).SetAttributeValue("value", g == "2" && num != "" ? num + Codes[j] : v);
                }
        }

        Refresh();
    }

    async Task PageSettings()
    {
        var fmt = Select(["А4 • книжная", "А3 • альбомная"], C.A("paper") == "A3Landscape" ? 1 : 0);
        var start = Input(C.A("startPage", "1"));
        var height = Input(C.A("height"));
        var inheritedWrap = S.Element("WrapMode")?.Value == "NextRow" ? "на следующие строки" : "в одной ячейке";
        var wrap = Select(["Как в проекте — " + inheritedWrap, "Несколько строк в одной ячейке", "Продолжить в строках ниже"], C.A("wrap") switch
        {
            "NextRow" => 2,
            "MultiLineInCell" => 1,
            _ => 0
        });
        var reg = S.Child("RegistrationList");
        var inheritedReg = reg.B("addToList", true) ? "включён" : "отключён";
        var register = Select(["Как в проекте — " + inheritedReg, "Добавлять в конец документа", "Не добавлять в этот документ"], C.Attribute("register") == null ? 0 : C.B("register") ? 1 : 2);
        var threshold = Input(C.A("threshold"));
        var regHint = Label("", 13);
        threshold.Watermark = "Как в проекте — " + reg.N("startingFromPage", 1);
        void ExplainRegistration()
        {
            bool enabled = register.SelectedIndex == 0 ? reg.B("addToList", true) : register.SelectedIndex == 1;
            threshold.IsEnabled = enabled;
            var count = threshold.Text == "" ? reg.N("startingFromPage", 1).ToString() : threshold.Text;
            regHint.Text = !enabled ? "Листа регистрации изменений не будет." : count == "1"
                ? "Лист регистрации изменений будет добавлен даже к одностраничному документу."
                : $"Лист регистрации добавится, если основных листов не меньше {count}.";
        }
        register.SelectionChanged += (_, _) => ExplainRegistration();
        threshold.TextChanged += (_, _) => ExplainRegistration();
        ExplainRegistration();
        var pe = Check("ВН по образцу ПЭ3", C.B("likePE"));
        var actual = Label("");
        var box = Stack(Label(Names[index], 17), Field("Формат", fmt), Field("Номер первого листа", start), Field("Длинный текст", wrap), Label("«Как в проекте» следует общим настройкам в разделе «Шрифты и переносы». Остальные варианты действуют только для этого документа.", 13), Field("Высота строки, мм", height), actual, Field("Лист регистрации изменений", register), Field("Минимум основных листов", threshold), regHint, Label("Пустые поля высоты и резерва используют значения проекта.", 13));
        box.MaxWidth = 625;
        if (index == 4)
            box.Children.Add(pe);
        var nums = new Dictionary<string, TextBox>();
        foreach (var pair in new[]
        {
            ("firstTop", "Первый лист • сверху"),
            ("firstBottom", "Первый лист • снизу"),
            ("nextTop", "Остальные • сверху"),
            ("nextBottom", "Остальные • снизу")
        }

        )
        {
            var t = Input(C.A(pair.Item1));
            nums[pair.Item1] = t;
            box.Children.Add(Field(pair.Item2, t));
        }

        XElement Updated()
        {
            var x = new XElement(P);
            var cfg = x.Config(index);
            cfg.SetAttributeValue("paper", fmt.SelectedIndex == 0 ? "A4Portrait" : "A3Landscape");
            cfg.SetAttributeValue("startPage", Number(start, 1));
            cfg.SetAttributeValue("height", height.Text == "" ? null : Mm(height));
            cfg.SetAttributeValue("wrap", new string[] { null, "MultiLineInCell", "NextRow" }[wrap.SelectedIndex]);
            cfg.SetAttributeValue("register", register.SelectedIndex == 0 ? null : register.SelectedIndex == 1);
            cfg.SetAttributeValue("threshold", threshold.Text == "" ? null : Number(threshold, 1));
            foreach (var (k, t) in nums)
                cfg.SetAttributeValue(k, t.Text == "" ? null : Number(t));
            if (index == 4)
                cfg.SetAttributeValue("likePE", pe.IsChecked);
            using var l = new Layout(x, index);
            actual.Text = $"Фактически   {l.Grid(true).height:0.###} мм / {l.Grid(false).height:0.###} мм";
            return cfg;
        }

        height.TextChanged += (_, _) =>
        {
            try
            {
                Updated();
            }
            catch (Exception e)
            {
                actual.Text = e.Message;
            }
        };
        Updated();
        if (await Dialog("Параметры листов", box, "Сохранить", 710, 730))
        {
            var cfg = Updated();
            w.Snapshot();
            C.ReplaceWith(new XElement(cfg));
            Refresh();
        }
    }

    async Task Fonts()
    {
        var f = S.Child("Font");
        var path = Input(f.A("source"));
        var system = Check("Системный шрифт", f.B("isSystemFont"));
        var italic = Check("Наклон", f.B("italic", true));
        var fonts = Select(FontManager.Current.SystemFonts.Select(x => x.Name).Order().ToArray(), 0);
        fonts.SelectionChanged += (_, _) =>
        {
            path.Text = fonts.SelectedItem?.ToString();
            system.IsChecked = true;
        };
        var choose = Async("TTF / OTF", async () =>
        {
            var file = await Pick("Шрифт", "*.ttf", "*.otf");
            if (file != null)
            {
                path.Text = file;
                system.IsChecked = false;
            }
        });
        var h = Input(S.Element("RowHeight")?.Value ?? "0");
        var top = Input(S.Element("ReserveRows").A("top", "0"));
        var bottom = Input(S.Element("ReserveRows").A("bottom", "0"));
        var wrap = Select(["Внутри ячейки", "В следующие строки"], S.Element("WrapMode")?.Value == "NextRow" ? 1 : 0);
        var reg = S.Child("RegistrationList");
        var add = Check("Лист регистрации изменений", reg.B("addToList", true));
        var n = Input(reg.A("startingFromPage", "1"));
        var extra = Check("Графа 30 над основной надписью", S.B("drawGraf30", true));
        var box = Stack(Label("Для всего проекта", 17), extra, Field("Перенос", wrap), Field("Высота, мм (0 — авто)", h), Field("Резерв сверху", top), Field("Резерв снизу", bottom), add, Field("Минимум листов", n), new Separator(), Field("Системные шрифты", fonts), Row(system, italic), Field("Имя или путь", Row(path, choose)), Label("Пустое поле — GOST_A.TTF. Размеры указаны в мм."));
        var sizes = new Dictionary<string, TextBox>();
        foreach (var pair in new[]
        {
            ("TableText", "Текст"),
            ("TableHeader", "Заголовок таблицы"),
            ("SectionHeader", "Раздел"),
            ("TitleBlockText", "Наименование"),
            ("TitleBlockLarge", "Обозначение")
        }

        )
        {
            var t = Input(f.Element(pair.Item1)?.Value ?? (pair.Item1 == "TitleBlockLarge" ? "5" : "3.5"));
            sizes[pair.Item1] = t;
            box.Children.Add(Field(pair.Item2, t));
        }

        box.Children.Add(Button("Восстановить размеры", () =>
        {
            h.Text = "0";
            foreach (var (k, t) in sizes)
                t.Text = k == "TitleBlockLarge" ? "5" : "3.5";
        }));
        if (!await Dialog("Шрифты и переносы", box, "Сохранить", 735, 705))
            return;
        var x = new XElement(P);
        var s = x.Child("Settings");
        var font = s.Child("Font");
        font.SetAttributeValue("source", path.Text);
        font.SetAttributeValue("isSystemFont", system.IsChecked);
        font.SetAttributeValue("italic", italic.IsChecked);
        foreach (var (k, t) in sizes)
            font.SetElementValue(k, Mm(t, 1, 20));
        s.SetAttributeValue("drawGraf30", extra.IsChecked);
        s.SetElementValue("RowHeight", Mm(h));
        s.SetElementValue("WrapMode", wrap.SelectedIndex == 1 ? "NextRow" : "MultiLineInCell");
        s.Child("ReserveRows").SetAttributeValue("top", Number(top));
        s.Child("ReserveRows").SetAttributeValue("bottom", Number(bottom));
        s.Child("RegistrationList").SetAttributeValue("addToList", add.IsChecked);
        s.Child("RegistrationList").SetAttributeValue("startingFromPage", Number(n, 1));
        for (int i = 0; i < 5; i++)
        {
            using var l = new Layout(x, i);
            l.Grid(true);
            l.Grid(false);
        }

        w.Snapshot();
        S.ReplaceWith(new XElement(s));
        Refresh();
    }

    async Task Preferences()
    {
        var dark = Check("Тёмная тема", Pref.B("dark"));
        var interval = Input(Pref.A("interval", "2"));
        var use = Check("Параметры этого проекта по умолчанию", false);
        if (await Dialog("Настройки программы", Stack(dark, Field("Автосохранение, мин", interval), use, Label(w.PreferencesFile)), "Сохранить", 630, 350))
        {
            Pref.SetAttributeValue("interval", Number(interval, 1, 1440));
            Pref.SetAttributeValue("dark", dark.IsChecked);
            if (use.IsChecked == true)
            {
                Pref.Element("Settings")?.Remove();
                Pref.Add(new XElement(S));
            }

            w.SavePrefs();
            ApplyTheme();
        }
    }
}
