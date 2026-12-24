partial class Editor
{
    static readonly (string Key, string Label)[] BomFields =
    [
        ("reference","Поз. обозначение"),
        ("componentName","Наименование"),
        ("document","Документ на поставку"),
        ("note","Комментарий / примечание"),
        ("supplier","Поставщик / производитель")
    ];

    async Task<XElement> ChooseBom(Import.Source source, XElement profile)
    {
        var names = source.Fields;
        if (names.Length == 0)
            throw new InvalidDataException("В схеме KiCad не найдены свойства компонентов.");
        var file = Path.GetFileName(source.Path);
        var saved = P.Element("KiCadBom");
        if (saved.A("project") != file)
            saved = null;
        var body = Stack(Label(file, 17), Label("Выберите поля из схемы KiCad. Под каждым списком показаны примеры значений."));
        var combos = new Dictionary<string, ComboBox>();
        var missing = new List<string>();
        var available = source.Components.Where(m => !m.GetValueOrDefault("Reference", "").StartsWith('#')
            && (profile.B("includeDnp") || !m.ContainsKey("_skip"))).ToList();
        var values = names.ToDictionary(k => k, k => available.Select(m => m.GetValueOrDefault(k, "").Trim()).Where(v => v.Length > 0).ToArray());
        foreach (var (key, label) in BomFields)
        {
            var required = key is "reference" or "componentName";
            var fallback = key switch
            {
                "document" => "Document,SupplyDocument,Документ,DOC",
                "note" => "Note,COMMENT,Comm,Value",
                "supplier" => "Supplier,Manufacturer,Поставщик,DOC",
                _ => Import.Defaults[key]
            };
            var standard = profile.A(key);
            if (standard == Import.Defaults[key] || standard == "")
                standard = fallback;
            var options = standard.Split(',').Concat(fallback.Split(','))
                .Select(s => Array.Find(names, n => n.Equals(s.Trim(), StringComparison.OrdinalIgnoreCase)))
                .Where(s => s != null).Distinct().ToList();
            var initial = options.FirstOrDefault(k => values[k].Length > 0) ?? options.FirstOrDefault();
            if (saved?.Attribute(key) is { } previous)
            {
                if (previous.Value == "" || names.Contains(previous.Value))
                    initial = previous.Value;
                else
                    missing.Add(previous.Value);
            }
            var combo = Select([required ? "— Выберите поле —" : "— Не заполнять —", .. names], Array.IndexOf(names, initial) + 1);
            combos[key] = combo;
            combo.Width = 350;
            combo.MaxDropDownHeight = 260;
            var sample = Label("", 12);
            sample.MaxWidth = 586;
            void Update()
            {
                var idx = combo.SelectedIndex;
                if (idx <= 0)
                {
                    sample.Text = required ? "Обязательное поле" : "Останется пустым";
                    return;
                }
                var vals = values[names[idx - 1]];
                string examples = string.Join("   ·   ", vals.Distinct().Take(3));
                sample.Text = $"Заполнено {vals.Length} из {available.Count}    " + (examples.Length > 85 ? examples[..85] + "…" : examples);
            }
            combo.SelectionChanged += (_, _) => Update();
            Update();
            body.Children.Add(Stack(Field(label, combo), sample));
        }
        var warning = Label(missing.Count == 0 ? "Выбор сохранится в проекте DocGOST2 после импорта." : "В схеме больше нет полей " + string.Join(", ", missing) + ". Проверьте замену.");
        body.Children.Add(warning);
        while (await Dialog("KiCad • поля BOM", body, "Далее", 690, 670))
        {
            var result = new XElement("KiCadBom", new XAttribute("project", file));
            foreach (var (key, combo) in combos)
                result.SetAttributeValue(key, combo.SelectedIndex > 0 ? names[combo.SelectedIndex - 1] : "");
            var id = result.A("reference");
            if (id != "" && result.A("componentName") != "" && values[id].Length > 0)
                return result;
            warning.Text = "Выберите заполненное позиционное обозначение и поле наименования.";
            warning.Foreground = Brushes.IndianRed;
            if (body.Parent is ScrollViewer old)
                old.Content = null;
        }
        return null;
    }
}
