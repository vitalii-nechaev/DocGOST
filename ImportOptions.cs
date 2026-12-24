partial class Editor
{
    async Task<XElement> ChooseImportOptions(Import.Source source, XElement profile)
    {
        string file = Path.GetFileName(source.Path);
        var saved = P.Element("ImportOptions");
        if (saved.A("project") != file)
            saved = null;
        var variables = source.Variables.Keys.Where(k => !k.StartsWith('_') && !Regex.IsMatch(k, @"^layer\d+$"))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var body = Stack(Label(file, 17), Label("Выберите переменную проекта или введите номер вручную без кода документа."));
        var fields = new Dictionary<string, (ComboBox choice, TextBox text)>();
        foreach (var (key, title) in new[] { ("number", "Децимальный номер изделия"), ("pcb", "Децимальный номер платы") })
        {
            string parameter = saved?.Attribute(key + "Field")?.Value ??
                profile.A(key, Import.Defaults[key]).Split(',').Select(k => k.Trim())
                .FirstOrDefault(k => source.Variables.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v));
            int idx = Array.FindIndex(variables, k => k.Equals(parameter, StringComparison.OrdinalIgnoreCase));
            var pick = Select(["Ввести вручную", .. variables], idx + 1);
            pick.Width = 330;
            var text = Input(saved.A(key), 330);
            text.Tag = key;
            string manual = text.Text;
            text.Watermark = key == "number" ? "АБВГ.123456.000" : "АБВГ.123456.001";
            void Update()
            {
                if (!text.IsReadOnly)
                    manual = text.Text;
                text.IsReadOnly = pick.SelectedIndex > 0;
                text.Text = text.IsReadOnly ? source.Variables[variables[pick.SelectedIndex - 1]] : manual;
            }
            pick.SelectionChanged += (_, _) => Update();
            Update();
            fields[key] = (pick, text);
            body.Children.Add(Stack(Label(title, 16), Field("Источник", pick), Field("Номер", text)));
        }
        var supplier = Check("Добавлять поставщика в наименования спецификации и ПЭ3", saved.B("appendSupplier", false));
        body.Children.Add(Stack(new Separator(), supplier, Label("В ВП поставщик выводится отдельно в графе «Поставщик».", 13)));
        if (source.Variables.GetValueOrDefault("_multilayer") == "false")
            body.Children.Add(Label("Одно- или двухслойная плата. Экспорт спецификации ПП будет отключён. Его можно включить вручную.", 13));
        if (!await Dialog("Импорт • обозначения и поставщик", body, "Далее", 690, 610))
            return null;
        var options = new XElement("ImportOptions", new XAttribute("project", file), new XAttribute("appendSupplier", supplier.IsChecked == true));
        foreach (var (key, (choice, text)) in fields)
        {
            options.SetAttributeValue(key, text.Text.Trim());
            options.SetAttributeValue(key + "Field", choice.SelectedIndex > 0 ? variables[choice.SelectedIndex - 1] : "");
        }
        return options;
    }
}
