using System.Text;
using System.Text.Json;
using Map = System.Collections.Generic.Dictionary<string, string>;

static class Import
{
    // Сокращаем только непрерывные серии из трёх и более позиций, например R1-R4.
    internal static string FormatReferences(string[] references)
    {
        string FullList() => string.Join(", ", references);
        if (references.Length < 3)
            return FullList();

        const string pattern = @"^(.*?)(\d+)$";
        var first = Regex.Match(references[0], pattern);
        if (!first.Success || !int.TryParse(first.Groups[2].Value, out var start))
            return FullList();

        var prefix = first.Groups[1].Value;
        for (int i = 1; i < references.Length; i++)
        {
            var current = Regex.Match(references[i], pattern);
            if (!current.Success || current.Groups[1].Value != prefix)
                return FullList();
            if (!int.TryParse(current.Groups[2].Value, out var number) || number != (long)start + i)
                return FullList();
        }

        return references[0] + "-" + references[^1];
    }


    public static readonly Dictionary<string, string> Defaults = new()
    {
        ["reference"] = "Reference,Designator",
        ["componentName"] = "PartNumber,NAME,Comment,Value,LibReference",
        ["supplier"] = "Manufacturer,DOC",
        ["note"] = "Note,Value",
        ["number"] = "PrjDocNumber",
        ["title"] = "TitleStr1,Title",
        ["pcb"] = "PcbDocNumber",
        ["pcbName"] = "PcbName",
        ["document"] = "Document,SupplyDocument"
    };
    static string Get(Map m, string keys) => keys.Split(',').Select(k => m.GetValueOrDefault(k.Trim())?.Trim()).FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? "";
    static readonly Regex Token = new(""" "((?:\\.|[^"\\])*)"|[()]|[^\s()"]+ """.Trim());
    static IEnumerable<string> Blocks(string s, string type)
    {
        int depth = 0, start = -1, level = 0;
        bool open = false;
        foreach (Match t in Token.Matches(s))
        {
            if (t.Value == "(")
            {
                depth++;
                open = true;
                continue;
            }

            if (t.Value == ")")
            {
                if (start >= 0 && depth == level)
                {
                    yield return s[start..(t.Index + 1)];
                    start = -1;
                }

                depth--;
            }
            else if (open && t.Value == type && start < 0)
            {
                start = t.Index - 1;
                level = depth;
            }

            open = false;
        }

        if (depth != 0)
            throw new FormatException("Незакрытые скобки в KiCad");
    }

    static string Q(Match m) => m.Groups[1].Success ? Regex.Unescape(m.Groups[1].Value) : m.Value;
    static void KiCad(string path, List<Map> list, Map vars)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        if (json.RootElement.TryGetProperty("text_variables", out var tv))
            foreach (var v in tv.EnumerateObject())
                vars[v.Name] = v.Value.ToString();
        var pcb = File.ReadAllText(Path.ChangeExtension(path, "kicad_pcb"));
        foreach (var layer in Blocks(pcb, "layer"))
        {
            if (!layer.Contains("(material "))
                continue;
            var material = Blocks(layer, "material").FirstOrDefault();
            var thick = Blocks(layer, "thickness").FirstOrDefault();
            if (material != null)
                vars["layer" + vars.Count] = Q(Token.Matches(material)[2]) + (thick == null ? "" : " " + Q(Token.Matches(thick)[2]) + " мм");
        }

        var copper = Blocks(pcb, "layers").SelectMany(layer => Regex.Matches(layer, @"\(\d+\s+""[^""]+\.Cu""\s+(?:signal|power|mixed|jumper)\b").Cast<Match>()).Count();
        if (copper > 0)
            vars["_multilayer"] = copper > 2 ? "true" : "false";
        ReadSheet(Path.ChangeExtension(path, "kicad_sch"), new HashSet<string>(), list);
    }

    static void ReadSheet(string file, HashSet<string> visited, List<Map> list)
    {
        file = Path.GetFullPath(file);
        if (!visited.Add(file))
            return;
        if (visited.Count > 1024)
            throw new InvalidDataException("Слишком много вложенных схем");
        var sch = File.ReadAllText(file);
        foreach (var sheet in Blocks(sch, "sheet"))
            foreach (var prop in Blocks(sheet, "property"))
            {
                var tokens = Token.Matches(prop);
                if (!Q(tokens[2]).Replace(" ", "").Equals("Sheetfile", StringComparison.OrdinalIgnoreCase))
                    continue;
                var child = Q(tokens[3]).Replace('/', Path.DirectorySeparatorChar);
                ReadSheet(Path.Combine(Path.GetDirectoryName(file), child), visited, list);
            }

        foreach (var sym in Blocks(sch, "symbol"))
        {
            if (!sym.Contains("(lib_id "))
                continue;
            var m = new Map(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in Blocks(sym, "property"))
            {
                var tokens = Token.Matches(prop);
                m[Q(tokens[2])] = Q(tokens[3]);
            }

            if (sym.Contains("(dnp yes)") || sym.Contains("(in_bom no)"))
                m["_skip"] = "1";
            var ids = Blocks(sym, "instances").SelectMany(b => Blocks(b, "reference")).Select(b => Q(Token.Matches(b)[2])).Distinct().ToList();
            if (ids.Count == 0)
                list.Add(m);
            else
                foreach (var id in ids)
                    list.Add(new Map(m, StringComparer.OrdinalIgnoreCase) { ["Reference"] = id });
        }
    }

    static string Decode(string file)
    {
        using var source = File.OpenRead(file);
        Span<byte> signature = stackalloc byte[8];
        if (source.Read(signature) == 8 && signature.SequenceEqual(new byte[] { 208, 207, 17, 224, 161, 177, 26, 225 }))
        {
            using var storage = OpenMcdf.RootStorage.OpenRead(file);
            using var stream = storage.TryOpenStorage("Board6", out var board) ? board.OpenStream("Data") : storage.OpenStream("FileHeader");
            using var reader = new BinaryReader(stream);
            var contents = new StringBuilder();
            while (stream.Position < stream.Length)
            {
                var prefix = reader.ReadUInt32();
                int size = (int)(prefix & 0xffffff);
                if (size > stream.Length - stream.Position)
                    throw new InvalidDataException($"Неверная длина записи в {file}, смещение {stream.Position - 4}");
                var record = reader.ReadBytes(size);
                if ((prefix >> 24) == 0)
                    contents.AppendLine(DecodeBytes(record).TrimEnd('\0'));
            }

            return contents.ToString();
        }

        return DecodeBytes(File.ReadAllBytes(file));
    }

    static string DecodeBytes(byte[] b)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(b);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1251).GetString(b);
        }
    }

    static Map Pairs(string s)
    {
        var m = new Map(StringComparer.OrdinalIgnoreCase);
        foreach (var line in s.Split('|', '\r', '\n'))
        {
            var kv = line.Trim('\0', ' ').Split('=', 2);
            if (kv.Length == 2 && kv[0].Length > 0)
                m[kv[0]] = Regex.Replace(kv[1], @"[\x00-\x1F]", "");
        }

        return m;
    }

    static void Altium(string path, List<Map> list, Map vars, Dictionary<string, string> variants)
    {
        var text = Decode(path);
        foreach (var block in Regex.Split(text, @"(?m)^\["))
        {
            var m = Pairs(block);
            if (block.StartsWith("ProjectVariant", StringComparison.OrdinalIgnoreCase))
                variants[Get(m, "Description")] = block;
            if (block.StartsWith("Parameter", StringComparison.OrdinalIgnoreCase) && m.ContainsKey("Name"))
                vars[m["Name"]] = Get(m, "Value");
            var doc = Get(m, "DocumentPath");
            if (doc.EndsWith(".pcbdoc", StringComparison.OrdinalIgnoreCase) && !vars.ContainsKey("_multilayer"))
            {
                var pcb = Decode(Path.Combine(Path.GetDirectoryName(path), doc.Replace('\\', Path.DirectorySeparatorChar)));
                var stack = Regex.Matches(pcb, @"(?i)V9_STACK_LAYER(\d+)_DIEL(TYPE|HEIGHT|MATERIAL)=([^\x00|\r\n]+)").Cast<Match>().GroupBy(m => m.Groups[1].Value);
                int count = 0;
                foreach (var layer in stack)
                {
                    string V(string key) => layer.FirstOrDefault(m => m.Groups[2].Value.Equals(key, StringComparison.OrdinalIgnoreCase))?.Groups[3].Value ?? "";
                    if (V("TYPE") is not ("1" or "2"))
                        continue;
                    var height = V("HEIGHT");
                    if (height.EndsWith("mil", StringComparison.OrdinalIgnoreCase))
                        height = (Num(height[..^3], 0) * .0254).ToString("0.####") + " мм";
                    vars["layer" + (++count)] = (V("MATERIAL") + " " + height).Trim();
                }

                if (count > 0)
                    vars["_multilayer"] = count > 1 ? "true" : "false";
            }

            if (!doc.EndsWith(".schdoc", StringComparison.OrdinalIgnoreCase))
                continue;
            var file = Path.GetFullPath(doc.Replace('\\', Path.DirectorySeparatorChar), Path.GetDirectoryName(Path.GetFullPath(path)));
            foreach (var part in Regex.Split(Decode(file), @"(?i)\|RECORD=1\|").Skip(1))
            {
                var records = Regex.Split(part, @"(?i)\|RECORD=\d+\|");
                var row = Pairs(records[0]);
                if (Get(row, "CurrentPartId") is not ("" or "1"))
                    continue;
                if (Get(row, "ComponentKindVersion2") == "5")
                    row["_skip"] = "1";
                foreach (var rec in records.Skip(1))
                {
                    var f = Pairs(rec);
                    if (f.ContainsKey("Name") && f.ContainsKey("Text"))
                        row[f["Name"]] = f["Text"];
                }

                list.Add(row);
            }
        }
    }

    public sealed record Source(string Path, List<Map> Components, Map Variables, Dictionary<string, string> Variants)
    {
        public string[] Fields => Components.SelectMany(m => m.Keys)
            .Where(k => k != "_skip" && !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static Source Scan(string path)
    {
        var list = new List<Map>();
        var vars = new Map(StringComparer.OrdinalIgnoreCase);
        var variants = new Dictionary<string, string>
        {
            {
                "Основное",
                ""
            }
        };
        if (path.EndsWith(".PrjPcb", StringComparison.OrdinalIgnoreCase))
            Altium(path, list, vars, variants);
        else
            KiCad(path, list, vars);
        return new Source(path, list, vars, variants);
    }

    public static List<XElement> Load(string path, XElement profile, XElement prefs) =>
        Build(Scan(path), profile, prefs, null);

    public static List<XElement> Build(Source source, XElement profile, XElement prefs, XElement mapping, XElement options = null)
    {
        var (path, list, vars, variants) = source;
        var result = new List<XElement>();
        // An explicit choice is one exact BOM property, including commas and spaces.
        string Field(Map m, string k) => mapping?.Attribute(k) is { } selected
            ? (m.GetValueOrDefault(selected.Value) ?? "").Trim()
            : Get(m, profile.A(k, Defaults[k]));
        foreach (var (variant, block) in variants)
        {
            var data = new Map(vars, StringComparer.OrdinalIgnoreCase);
            var mods = block.Split('\n').Where(l => Regex.IsMatch(l, @"(?i)^(Param)?Variation\d+=")).Select(l => Pairs(l.Split('=', 2)[1])).ToList();
            foreach (var mod in mods.Where(m => m.ContainsKey("ParameterName")))
                data[mod["ParameterName"]] = Get(mod, "ParameterValue,Value");
            var p = New();
            p.SetAttributeValue("variant", variant);
            if (options != null)
                p.Add(new XElement(options));
            SetBoardType(p, Get(data, "_multilayer"));
            string NumberFor(string key)
            {
                if (options == null)
                    return Field(data, key);
                var property = options.A(key + "Field");
                return property == "" ? options.A(key).Trim() : data.GetValueOrDefault(property, "").Trim();
            }
            var product = NumberFor("number");
            var board = NumberFor("pcb");
            p.Child("Settings").SetElementValue("AltiumVariant", variant);
            if (mapping != null)
                p.Add(new XElement(mapping));
            var parts = p.Child("Parts");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in list)
            {
                var m = new Map(raw, StringComparer.OrdinalIgnoreCase);
                var id = Field(m, "reference");
                if (id == "" || id.StartsWith('#') || !seen.Add(id))
                    continue;
                foreach (var mod in mods.Where(m => Get(m, "Designator") == id))
                {
                    if (Get(mod, "Kind") == "1")
                        m["_skip"] = "1";
                    if (mod.TryGetValue("ParameterName", out var param))
                        m[param] = Get(mod, "ParameterValue,Value");
                    foreach (var pair in mod)
                        m[pair.Key] = pair.Value;
                }

                var g = prefs.Elements("Group").FirstOrDefault(e => e.A("key") == Regex.Match(id, @"^\D+").Value);
                parts.Add(new XElement("Part",
                    new XAttribute("id", id),
                    new XAttribute("name", Field(m, "componentName")),
                    new XAttribute("supplier", Field(m, "supplier")),
                    new XAttribute("document", Field(m, "document")),
                    new XAttribute("note", Field(m, "note")),
                    new XAttribute("group", g.A("value")),
                    new XAttribute("plural", g.A("plural")),
                    new XAttribute("dnp", m.ContainsKey("_skip"))));
            }

            if (!parts.HasElements)
                throw new InvalidDataException("Нет компонентов. Проверьте формат схемы и поле позиционного обозначения.");
            for (int i = 0; i < 5; i++)
            {
                foreach (var (g, key) in new[]
                {
                    ("9", "CompanyName"),
                    ("11a", "DrawnBy"),
                    ("11b", "CheckedBy"),
                    ("11c", "SoglasBy"),
                    ("11d", "NormInspection"),
                    ("11e", "ApprovedBy")
                }

                )
                    p.Graph(i, g).SetAttributeValue("value", Get(data, key));
                var number = i == 1 ? board : product;
                if (i != 0)
                    p.Graph(i, "25").SetAttributeValue("value", product);
                var title = Field(data, i == 1 ? "pcbName" : "title");
                p.Graph(i, "2").SetAttributeValue("value", number == "" ? "" : number + Codes[i]);
                var documentTitle = title + " " + Get(data, "TitleStr2");
                if (title == "")
                    documentTitle = i == 1 ? "Печатная плата" : Path.GetFileNameWithoutExtension(path);
                p.Graph(i, "1a").SetAttributeValue("value", documentTitle);
            }

            void Add(int i, string key, params (string, string)[] attrs)
            {
                var r = new XElement("Row",
                    new XAttribute("origin", key));
                foreach (var (a, b) in attrs)
                    r.SetAttributeValue(a, b);
                r.SetAttributeValue("baseline", string.Join("¦", r.Attributes().Select(a => a.Value)));
                p.Doc(i).Add(r);
            }

            p.Doc(0).Add(AssemblyDrawing(product));
            foreach (int i in new[]
            {
                2,
                3
            }

            )
                Add(0, Kinds[i], ("section", "1"), ("name", Names[i]), ("designation", p.Graph(i, "2").A("value")), ("format", i == 3 ? "А3" : "А4"));
            Add(0, "pcb", ("section", "4"), ("name", "Печатная плата"), ("position", "Авто"), ("quantity", "1"), ("designation", board));
            foreach (var layer in data.Where(k => Regex.IsMatch(k.Key, @"^layer\d+$")).GroupBy(k => k.Value))
                Add(1, layer.First().Key, ("section", "7"), ("name", layer.Key), ("quantity", layer.Count().ToString()));
            var sorted = parts.Elements().Where(e => profile.B("includeDnp") || !e.B("dnp")).OrderBy(e => Regex.Replace(e.A("id"), @"\d+", n => n.Value.PadLeft(8, '0')));
            string prev = null;
            foreach (var batch in sorted.GroupBy(e => (e.A("group"), e.A("name"), e.A("supplier"), e.A("note"), e.A("document"))))
            {
                var f = batch.First();
                var ids = FormatReferences(batch.Select(part => part.A("id")).ToArray());
                var n = batch.Count().ToString();
                var group = f.A("group");
                if (group != "" && group != prev)
                {
                    foreach (int i in new[]
                    {
                        2,
                        3
                    }

                    )
                        Add(i, "heading:" + group, ("name", f.A("plural")), ("underlined", "true"));
                }

                prev = group;
                string supplier = f.A("supplier");
                string document = f.A("document");
                // Some libraries store both roles in one property (e.g. DOC).
                if (string.Equals(document, supplier, StringComparison.OrdinalIgnoreCase))
                    document = "";
                string caption = string.Join(" ", new[] { f.A("name"), document, options.B("appendSupplier", false) ? supplier : "" }
                    .Where(v => v != "").Distinct(StringComparer.OrdinalIgnoreCase));
                Add(2, ids, ("designator", ids), ("document", f.A("document")), ("name", caption), ("quantity", n), ("note", f.A("note")));
                Add(0, ids, ("section", "6"), ("document", f.A("document")), ("name", (group + " " + caption).Trim()), ("position", "Авто"), ("quantity", n), ("note", ids));
                Add(3, ids, ("name", f.A("name")), ("supplier", f.A("supplier")), ("document", f.A("document")), ("quantityIzdelie", n), ("quantityTotal", n), ("note", f.A("note")));
            }

            result.Add(p);
        }

        return result;
    }

    public static XElement AssemblyDrawing(string number)
    {
        var row = new XElement("Row", new XAttribute("origin", "AssemblyDrawing"),
            new XAttribute("section", 1), new XAttribute("format", "А2"),
            new XAttribute("designation", string.IsNullOrWhiteSpace(number) ? "" : Code(number) + "СБ"),
            new XAttribute("name", "Сборочный чертёж"));
        row.SetAttributeValue("baseline", string.Join("¦", row.Attributes().Select(a => a.Value)));
        return row;
    }

    public static void SetBoardType(XElement project, string multilayer)
    {
        if (!bool.TryParse(multilayer, out bool multi))
            return;
        project.Child("Settings").SetElementValue("IsPcbMultilayer", multi);
        if (!multi)
            project.Config(1).SetAttributeValue("exportEnabled", false);
    }

    static string Describe(XElement r) => string.Join(" • ", r.Attributes().Where(a => Labels.ContainsKey(a.Name.LocalName) && a.Value != "").Select(a => a.Value));
    public record Change(string Description, bool Conflict, Action Apply);
    public static IEnumerable<Change> Diff(XElement old, XElement incoming)
    {
        if (incoming.Element("ImportOptions") != null)
        {
            for (int j = 0; j < 5; j++)
                foreach (var graph in j == 0 ? new[] { "2" } : new[] { "2", "25" })
                {
                    var value = incoming.Graph(j, graph).A("value");
                    var current = old.Element("TitleBlocks")?.Elements("TitleBlock").FirstOrDefault(t => t.A("document") == Kinds[j])?.Elements("Field").FirstOrDefault(f => f.A("graph") == graph);
                    if (value == "" || value == current.A("value"))
                        continue;
                    int docIndex = j;
                    yield return new(Names[j] + " • " + (graph == "2" ? "Обозначение" : "Первое применение") + "   " + current.A("value") + " → " + value, false,
                        () => old.Graph(docIndex, graph).SetAttributeValue("value", value));
                }
        }
        for (int i = 0; i < 4; i++)
        {
            var target = old.Doc(i);
            var rows = incoming.Doc(i).Elements("Row").ToList();
            foreach (var r in target.Elements("Row").Where(e => e.A("origin") != ""))
            {
                var other = rows.FirstOrDefault(e => e.A("origin") == r.A("origin"));
                if (other == null && r.A("name") != "")
                {
                    var matches = rows.Where(e => e.A("name") == r.A("name") && e.A("supplier") == r.A("supplier")).ToArray();
                    if (matches.Length == 1)
                        other = matches[0];
                }

                rows.Remove(other);
                if (other != null && other.A("baseline") == r.A("baseline"))
                    continue;
                yield return new(Names[i] + " • " + r.A("origin") + "   " + Describe(r) + " → " + (other == null ? "удалить" : Describe(other)), r.B("edited"), () =>
                {
                    if (other == null)
                        r.Remove();
                    else
                        r.ReplaceWith(new XElement(other));
                });
            }

            foreach (var row in rows)
            {
                bool assembly = row.A("origin") == "AssemblyDrawing";
                if (assembly && target.Elements("Row").Any(r => r.A("section") == "1" &&
                    (r.A("name").Trim().Replace('ё', 'е').Equals("Сборочный чертеж", StringComparison.OrdinalIgnoreCase) ||
                     r.A("designation").EndsWith("СБ", StringComparison.OrdinalIgnoreCase))))
                    continue;
                yield return new(Names[i] + " • + " + row.A("origin") + " " + row.A("name"), false, () =>
                {
                    if (assembly)
                        target.AddFirst(new XElement(row));
                    else
                        target.Add(new XElement(row));
                });
            }
        }
    }
}
