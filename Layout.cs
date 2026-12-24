using SkiaSharp;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf;

sealed class Layout : IDisposable
{
    readonly XElement p, s, c, font;
    readonly int i;
    readonly SKPaint ink = new()
    {
        IsAntialias = true,
        Color = SKColors.Black,
        IsLinearText = true,
        SubpixelText = true
    };
    readonly SKPaint pen = new()
    {
        IsAntialias = true,
        Color = SKColors.Black,
        Style = SKPaintStyle.Stroke
    };
    readonly SKTypeface face;
    readonly string[] fields;
    readonly double[] widths;
    readonly double width, body, header;
    readonly bool split;
    public List<string> Warnings = new();
    public record Line(string[] Text, bool Heading = false, bool Note = false, bool Underline = false);
    public List<List<Line>> Pages = new();
    public bool Register;
    public int Count => Pages.Count + (Register ? 1 : 0);
    public static string FontPath => Path.Combine(AppContext.BaseDirectory, "Fonts", "GOST_A.TTF");

    double Size(string key, double d = 3.5) => Num(font.Element(key)?.Value, d);
    double text => Size("TableText");

    public Layout(XElement project, int index)
    {
        p = project;
        i = index;
        s = p.Child("Settings");
        c = p.Config(i);
        font = s.Child("Font");
        var src = font.A("source");
        if (src == "")
            src = FontPath;
        else if (!font.B("isSystemFont") && !Path.IsPathRooted(src))
            src = File.Exists(Path.Combine(AppContext.BaseDirectory, "Fonts", src)) ? Path.Combine(AppContext.BaseDirectory, "Fonts", src) : Path.Combine(AppContext.BaseDirectory, src);
        if (font.A("source") == "" && !File.Exists(src))
            throw new IOException("Выберите системный шрифт или файл TTF/OTF в разделе «Шрифты и переносы». По умолчанию ожидается Fonts/GOST_A.TTF.");
        face = font.B("isSystemFont") && font.A("source") != "" ? SKTypeface.FromFamilyName(src) : SKTypeface.FromFile(src);
        if (font.B("isSystemFont") && font.A("source") != "" && !SKFontManager.Default.FontFamilies.Contains(src, StringComparer.OrdinalIgnoreCase))
            throw new IOException("Системный шрифт не установлен: " + src);
        if (face == null)
            throw new IOException("Недоступен шрифт " + src);
        ink.Typeface = face;
        ink.TextSkewX = font.B("italic", true) && !face.IsItalic ? -.20f : 0;
        width = c.A("paper") == "A3Landscape" ? 420 : 210;
        body = width - 25;
        header = i == 3 ? 27 : 15;
        if ((width == 420) != (i == 3))
            Warnings.Add("Изменён формат листа");
        fields = Fields(i, c).Where(k => k != "supplierRef").ToArray();
        widths = i switch
        {
            0 or 1 => [6, 6, 8, 70, 63, 10, 22],
            3 => [7, 60, 45, 70, 55, 70, 16, 16, 16, 16, 24],
            4 when !c.B("likePE") => [12, 58, 80, 35],
            _ => [20, 110, 10, 45]
        };
        var sum = widths.Sum();
        for (int k = 0; k < widths.Length; k++)
            widths[k] *= body / sum;
        split = c.A("wrap", s.Element("WrapMode")?.Value) == "NextRow";
        if (Requested > 0 && Requested < 8)
            Warnings.Add("Высота меньше 8 мм");
        if (Requested > 0)
            Warnings.Add("Пользовательская высота строки " + Requested + " мм");
        if (font.A("source") != "")
            Warnings.Add("Пользовательская гарнитура");
        foreach (var el in font.Elements())
            if (Num(el.Value, 0) is not (2.5 or 3.5 or 5 or 7 or 10))
                Warnings.Add("Пользовательская высота шрифта " + el.Value);
    }

    double Requested => Num(c.A("height"), Num(s.Element("RowHeight")?.Value, 0));

    public (int count, double height, int top, int bottom) Grid(bool first)
    {
        bool graph30 = s.B("drawGraf30", true);
        double h = first ? (graph30 ? (i == 3 ? 198 : 203.78) : (i == 3 ? 214.5 : 230.36)) : (i == 3 ? 245 : 257);
        int count = Requested == 0 ? (first ? (graph30 ? (i == 3 ? 24 : 23) : 26) : 29) : (int)Math.Floor(h / Requested + .0001);
        var reserve = s.Element("ReserveRows");
        string key = first ? "first" : "next";
        int top = c.N(key + "Top", reserve.N("top")), bottom = c.N(key + "Bottom", reserve.N("bottom"));
        if (count < 1 || count > 100 || top < 0 || bottom < 0 || top + bottom >= count)
            throw new InvalidDataException("Проверьте высоту и резерв строк");
        return (count, h / count, top, bottom);
    }

    void Font(double mm)
    {
        if (mm < 1 || mm > 20)
            throw new InvalidDataException("Высота шрифта вне диапазона 1–20 мм");
        ink.TextSize = 100;
        var rect = new SKRect();
        ink.MeasureText("Н", ref rect);
        ink.TextSize = (float)(100 * mm / Math.Max(1, rect.Height));
    }

    double Measure(string t, double mm)
    {
        Font(mm);
        return ink.MeasureText(t);
    }

    public string[] Wrap(string value, double w, double mm)
    {
        var lines = new List<string>();
        foreach (var part in value.Replace("\r", "").Split('\n'))
        {
            var rest = part.Trim();
            while (rest.Length > 0 && Measure(rest, mm) > w - 1.3)
            {
                int lo = 0, hi = rest.Length;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2;
                    if (Measure(rest[..mid], mm) <= w - 1.3)
                        lo = mid;
                    else
                        hi = mid;
                }

                if (lo == 0)
                    throw new InvalidDataException("Слишком узкая графа для «" + rest[0] + "»");
                int cut = rest.LastIndexOf(' ', lo);
                if (cut < 1)
                    cut = lo;
                lines.Add(rest[..cut]);
                rest = rest[cut..].TrimStart();
            }

            lines.Add(rest);
        }

        return lines.ToArray();
    }

    public string G(string key) => p.Stamp(i).Elements("Field").FirstOrDefault(f => f.A("graph") == key).A("value");
    public string[] Title()
    {
        var lines = Wrap(G("1a"), 70, Size("TitleBlockText"));
        if (lines.Length > (width == 420 ? 2 : 3))
            throw new InvalidDataException(Names[i] + " • графа 1а. Сократите наименование или уменьшите шрифт.");
        return lines;
    }

    public void Plan()
    {
        Pages.Clear();
        Title();
        Grid(false);
        List<Line> page = null;
        int limit = 0, total = 0;
        void Next(bool continuation)
        {
            var grid = Grid(Pages.Count == 0);
            total = grid.count;
            limit = total - grid.bottom;
            page = new();
            Pages.Add(page);
            if (!continuation)
                while (page.Count < grid.top)
                    page.Add(null);
        }

        Next(false);
        void Ensure(int need)
        {
            if (Pages.Count > 1)
                while (page.Count < Grid(false).top)
                    page.Add(null);
            if (page.Count + need > limit)
                Next(false);
            if (page.Count + need > limit)
                throw new InvalidDataException("Недостаточно строк после резервирования");
        }

        int serial = 0;
        int pos = 0;
        string prev = "";
        foreach (var row in p.Doc(i).Elements("Row"))
        {
            string section = row.A("section");
            bool heading = i < 2 && section != prev && row.N("section") > 0;
            prev = section;
            if (heading)
            {
                // Reserve the heading, a separator and at least one item together.
                int required = row.B("underlined") ? 4 : 3;
                Ensure(required);
                if (page.Count + required < limit)
                    page.Add(null);
                var name = Sections.ElementAtOrDefault(row.N("section")) ?? section;
                page.Add(new Line([name], true));
                page.Add(null);
            }
            else
                Ensure(row.B("underlined") ? 2 : 1);
            var lines = fields.Select((f, k) =>
            {
                string value = row.A(f);
                if (i == 3 && f == "designator")
                    value = (++serial).ToString();
                if (i == 4 && f == "position" && value == "")
                    value = (++serial).ToString();
                if (f == "position" && value == "Авто")
                    value = (++pos).ToString();
                else if (f == "position" && int.TryParse(value, out int manual))
                    pos = manual;
                if (f == "designation")
                    value = Code(value);
                return Wrap(value, widths[k], text);
            }).ToArray();
            int count = lines.Max(a => a.Length);
            if (!split)
            {
                page.Add(new Line(lines.Select(a => string.Join("\n", a)).ToArray(), Underline: row.B("underlined")));
                continue;
            }

            for (int j = 0; j < count; j++)
            {
                if (page.Count == total)
                    Next(true);
                page.Add(new Line(lines.Select(a => a.ElementAtOrDefault(j) ?? "").ToArray(), Underline: row.B("underlined")));
            }
        }

        var notes = p.Doc(i).Elements("Note").Where(e => !string.IsNullOrWhiteSpace(e.Value)).ToList();
        if (i < 2 && notes.Count > 0)
        {
            Ensure(3);
            page.Add(new Line(["Примечания:"], Note: true));
            int n = 0;
            foreach (var note in notes)
            {
                Ensure(1);
                foreach (var line in Wrap(++n + ". " + note.Value, body - widths.Take(3).Sum(), text))
                {
                    if (page.Count == total)
                        Next(true);
                    page.Add(new Line([line], Note: true));
                }
            }
        }

        var reg = s.Element("RegistrationList");
        Register = c.B("register", reg.B("addToList", true)) && Pages.Count >= c.N("threshold", reg.N("startingFromPage", 1));
    }

    SKCanvas canvas;
    void Rule(double x, double y, double x2, double y2, double weight = .25)
    {
        pen.StrokeWidth = (float)weight;
        canvas.DrawLine((float)x, (float)y, (float)x2, (float)y2, pen);
    }

    void Box(double x, double y, double w, double h, double weight = .5)
    {
        pen.StrokeWidth = (float)weight;
        canvas.DrawRect((float)x, (float)y, (float)w, (float)h, pen);
    }

    void Print(string t, double x, double y, double w, double h, double mm = 2.5, bool left = false, bool underline = false, bool fixedSize = false)
    {
        if (string.IsNullOrWhiteSpace(t))
            return;
        if (!face.ContainsGlyphs(t.Replace("\n", "")))
            throw new InvalidDataException("В шрифте отсутствуют символы для текста «" + t + "». Выберите другую гарнитуру.");
        var lines = t.Split('\n');
        double original = mm;
        while (lines.Any(l => Measure(l, mm) > w - .7) || mm * (lines.Length * 1.35 - .25) > h - .15)
        {
            if (fixedSize || mm <= 1.55)
                throw new InvalidDataException(Names[i] + " • текст не помещается: " + t + ". Измените перенос или размер шрифта.");
            mm -= .1;
        }

        if (original - mm > .15 && original >= 3.5)
            Warnings.Add("Уменьшен текст «" + t.Replace('\n', ' ') + "» до " + mm.ToString("0.0") + " мм");
        double b = y + h / 2 + mm * .48 - (lines.Length - 1) * mm * .675;
        foreach (var line in lines)
        {
            var len = Measure(line, mm);
            var a = x + (left ? .65 : (w - len) / 2);
            foreach (char symbol in line)
                printed.Add(symbol);
            canvas.DrawText(line, (float)a, (float)b, ink);
            if (underline)
                Rule(a, b + .45, a + len, b + .45, .2);
            b += mm * 1.35;
        }
    }

    void Vertical(string t, double x, double y, double w, double h)
    {
        canvas.Save();
        canvas.Translate((float)x, (float)(y + h));
        canvas.RotateDegrees(-90);
        Print(t, 0, 0, h, w);
        canvas.Restore();
    }

    void Stamp(double W, int page)
    {
        double x = W - 190;
        bool first = page == 0;
        double y = first ? 252 : 277;
        string number = Code(G("2"));
        var start = c.N("startPage", 1);
        Box(x, y, 185, 292 - y);
        for (int j = 1; j < (first ? 8 : 3); j++)
            Rule(x, y + 5 * j, x + 65, y + 5 * j);
        foreach (int offset in new[]
        {
            7,
            17,
            40,
            55,
            65
        }

        )
            Rule(x + offset, y, x + offset, offset == 7 && first ? 267 : 292, .45);
        string[] caps = ["Изм.", "Лист", "№ докум.", "Подп.", "Дата"];
        int[] a = [0, 7, 17, 40, 55, 65];
        for (int j = 0; j < 5; j++)
            Print(caps[j], x + a[j], first ? 262 : 287, a[j + 1] - a[j], 5, 2);
        if (first)
        {
            Rule(x + 65, 267, x + 185, 267, .5);
            Rule(x + 135, 267, x + 135, 292, .5);
            Rule(x + 135, 272, x + 185, 272);
            Rule(x + 135, 277, x + 185, 277, .5);
            foreach (int dx in new[]
            {
                150,
                165
            }

            )
                Rule(x + dx, 267, x + dx, 277);
            Print(number, x + 65, 252, 120, 15, Size("TitleBlockLarge", 5));
            Print(string.Join("\n", Title()), x + 65, 267, 70, 18, Size("TitleBlockText"), fixedSize: true);
            Print(G("1b") != "" ? G("1b") : i >= 2 ? Names[i] : "", x + 65, 285, 70, 7, 2.5);
            Print("Лит.", x + 135, 267, 15, 5);
            Print("Лист", x + 150, 267, 15, 5);
            Print("Листов", x + 165, 267, 20, 5);
            for (int j = 0; j < 3; j++)
            {
                if (j > 0)
                    Rule(x + 135 + 5 * j, 272, x + 135 + 5 * j, 277);
                Print(G("4" + "abc"[j]), x + 135 + 5 * j, 272, 5, 5);
            }

            Print(start.ToString(), x + 150, 272, 15, 5);
            Print((start + Count - 1).ToString(), x + 165, 272, 20, 5);
            Print(G("9"), x + 135, 277, 50, 15, Size("TitleBlockText"));
            Print(G("14a"), x, 257, 7, 5);
            Print(G("15a"), x + 7, 257, 10, 5);
            Print(G("16a"), x + 17, 257, 23, 5);
            string[] roles = ["Разраб.", "Пров.", G("10"), "Н. контр.", "Утв."];
            for (int j = 0; j < 5; j++)
            {
                Print(roles[j], x, 267 + j * 5, 17, 5, 2.3, left: true);
                Print(G("11" + "abcde"[j]), x + 17, 267 + j * 5, 23, 5, 2.5, left: true);
            }

            if (s.B("drawGraf30", true))
            {
                Box(x + 65, 230, 120, 14);
                Rule(x + 79, 230, x + 79, 244, .5);
                Rule(x + 132, 230, x + 132, 244, .5);
                Print(G("27"), x + 65, 230, 14, 14);
                Print(G("28"), x + 79, 230, 53, 14);
                Print(G("29"), x + 132, 230, 53, 14);
                Box(x + 65, 244, 120, 8);
                Print(G("30"), x + 65, 244, 120, 8);
            }

            Box(8, 5, 12, 120);
            Rule(13, 5, 13, 125);
            Rule(8, 65, 20, 65);
            Vertical("Справ. №", 8, 5, 5, 60);
            Vertical(G("24"), 13, 5, 7, 60);
            Vertical("Перв. примен.", 8, 65, 5, 60);
            Vertical(G("25"), 13, 65, 7, 60);
        }
        else
        {
            Rule(x + 175, 277, x + 175, 292);
            Rule(x + 175, 284, x + 185, 284);
            Print(number, x + 65, 277, 110, 15, Size("TitleBlockLarge", 5));
            Print("Лист", x + 175, 277, 10, 7);
            Print((start + page).ToString(), x + 175, 284, 10, 8);
        }

        Box(8, 147, 12, 145);
        Rule(13, 147, 13, 292);
        double sy = 147;
        int z = 0;
        foreach (var label in new[]
        {
            "Подп. и дата",
            "Инв. № дубл.",
            "Взам. инв. №",
            "Подп. и дата",
            "Инв. № подл."
        }

        )
        {
            var h = z is 0 or 3 ? 35 : 25;
            Rule(8, sy, 20, sy);
            Vertical(label, 8, sy, 5, h);
            Vertical(G(new[] { "23", "22", "21", "20", "19" }[z++]), 13, sy, 7, h);
            sy += h;
        }

        Print("Копировал", W - 100, 292, 40, 5, 2);
        Print(W == 420 ? "Формат А3" : "Формат А4", W - 40, 292, 35, 5, 2);
    }

    public void Draw(SKCanvas target, int n)
    {
        canvas = target;
        canvas.Clear(SKColors.White);
        bool reg = n == Pages.Count;
        double w = reg ? 210 : width;
        Box(20, 5, w - 25, 287, .65);
        Stamp(w, n);
        if (reg)
        {
            Print("Лист регистрации изменений", 20, 5, 185, 10, 3.5);
            Rule(20, 15, 205, 15);
            Print("Номера листов (страниц)", 30, 15, 76, 9, 3.5);
            Rule(30, 24, 106, 24);
            double[] boundaries = [20, 30, 49, 68, 87, 106, 125, 144, 168, 186.5, 205];
            string[] titles = ["Изм.", "изменен-\nных", "заменен-\nных", "новых", "аннулиро-\nванных", "Всего\nлистов\n(страниц)\nв доку-\nменте", "Номер\nдоку-\nмента", "Входящий\nномер\nсопроводи-\nтельного\nдокумента\nи дата", "Подпись", "Дата"];
            // Match the preceding main sheet exactly, leaving the remainder above the stamp.
            double rowHeight = Grid(Pages.Count == 1).height;
            int rowCount = (int)Math.Floor(235 / rowHeight + 1e-8);
            double tableEnd = 42 + rowHeight * rowCount;
            for (int j = 0; j < titles.Length; j++)
            {
                double left = boundaries[j], top = j is >= 1 and <= 4 ? 24 : 15;
                if (j > 0)
                    Rule(left, j is >= 2 and <= 4 ? 24 : 15, left, tableEnd);
                Print(titles[j], left, top, boundaries[j + 1] - left, 42 - top, 2.5);
            }

            for (int j = 0; j <= rowCount; j++)
                Rule(20, 42 + rowHeight * j, 205, 42 + rowHeight * j, j == rowCount ? .5 : .25);
            return;
        }

        var grid = Grid(n == 0);
        double y = 5 + header;
        double x = 20;
        int k = 0;
        foreach (var field in fields)
        {
            double dw = widths[k++];
            Rule(x, i == 3 && k is >= 8 and <= 10 ? 14 : 5, x, y + grid.height * grid.count, .45);
            if (i == 3 && k == 1)
                Vertical("№ строки", x, 5, dw, header);
            else if (i == 3 && k is >= 7 and <= 10)
            {
                if (k == 7)
                {
                    Rule(x, 14, x + dw * 4, 14);
                    Print("Количество", x, 5, dw * 4, 9, Size("TableHeader"));
                }

                Print(new[] { "на из-\nделие", "в ком-\nплекты", "на ре-\nгулир.", "всего" }[k - 7], x, 14, dw, 18, Size("TableHeader"));
            }
            else if (i == 4 && !c.B("likePE") && k == 1)
                Print("№\nстроки", x, 5, dw, header, Size("TableHeader"));
            else if (i == 3 && k == 4)
                Print("Обозначение\nдокумента на поставку", x, 5, dw, header, Size("TableHeader"));
            else if (i == 3 && k == 3)
                Print("Код\nпродукции", x, 5, dw, header, Size("TableHeader"));
            else if (i == 3 && k == 6)
                Print("Куда входит\n(обозначение)", x, 5, dw, header, Size("TableHeader"));
            else if (i < 2 && (k <= 3 || k == 6))
                Vertical(Labels[field], x, 5, dw, header);
            else
                Print(field == "designator" && i == 3 ? "№" : field == "quantity" ? "Кол." : Labels[field].Replace(" ", "\n"), x, 5, dw, header, Size("TableHeader"));
            x += dw;
        }

        Rule(20, y, w - 5, y, .55);
        for (int j = 0; j < grid.count; j++)
        {
            double h = grid.height;
            var line = Pages[n].ElementAtOrDefault(j);
            Rule(20, y + h, w - 5, y + h);
            if (line != null)
            {
                if (line.Note)
                {
                    double dx = widths.Take(3).Sum();
                    Print(line.Text[0], 20 + dx, y, body - dx, h, text, true);
                }
                else if (line.Heading)
                    Print(line.Text[0], 20 + widths.Take(4).Sum(), y, widths[4], h, Size("SectionHeader"), underline: true);
                else
                {
                    x = 20;
                    for (k = 0; k < fields.Length; k++)
                    {
                        Print(line.Text[k], x, y, widths[k], h, text, fields[k] is "name" or "designation" or "note", line.Underline && fields[k] == "name");
                        x += widths[k];
                    }
                }
            }

            y += h;
        }
    }

    readonly HashSet<char> printed = new();
    // GOST_A aliases several Cyrillic glyphs to Latin-1. Skia selects the
    // lowest codepoint when exporting. Use the actual input characters instead.
    byte[] WithUnicode(MemoryStream source)
    {
        if (font.A("source") != "" || printed.Count == 0)
            return source.ToArray();
        source.Position = 0;
        using var pdf = PdfReader.Open(source, PdfDocumentOpenMode.Modify);
        var map = new SortedDictionary<ushort, char>();
        foreach (var c in printed.Order())
        {
            var glyph = face.GetGlyphs(c.ToString()).FirstOrDefault();
            if (glyph != 0)
                map[glyph] = c;
        }

        var body = new System.Text.StringBuilder();
        foreach (var chunk in map.Chunk(100))
        {
            body.AppendLine($"{chunk.Length} beginbfchar");
            foreach (var pair in chunk)
                body.AppendLine($"<{pair.Key:X4}> <{(int)pair.Value:X4}>");
            body.AppendLine("endbfchar");
        }

        foreach (var obj in pdf.Internals.GetAllObjects().OfType<PdfDictionary>())
        {
            if (obj.Elements.GetName("/Subtype") != "/Type0" || obj.Elements.GetDictionary("/ToUnicode") is not { } cm)
                continue;
            var original = System.Text.Encoding.ASCII.GetString(cm.Stream.UnfilteredValue);
            int start = original.IndexOf("endcodespacerange", StringComparison.Ordinal);
            int end = original.IndexOf("endcmap", StringComparison.Ordinal);
            if (start < 0 || end <= start)
                throw new InvalidDataException("Неверная таблица символов PDF");
            cm.Elements.Remove("/Filter");
            cm.Stream.Value = System.Text.Encoding.ASCII.GetBytes(original[..start] + "endcodespacerange\n" + body + original[end..]);
        }

        using var result = new MemoryStream();
        pdf.Save(result, false);
        return result.ToArray();
    }

    public byte[] Render()
    {
        using var stream = new MemoryStream();
        using (var doc = SKDocument.CreatePdf(stream))
        {
            for (int n = 0; n < Count; n++)
            {
                const float scale = 72f / 25.4f;
                var cv = doc.BeginPage((float)(n == Pages.Count ? 210 : width) * scale, 297 * scale);
                cv.Scale(scale);
                Draw(cv, n);
                doc.EndPage();
            }

            doc.Close();
        }

        return WithUnicode(stream);
    }

    public byte[] Preview(int page)
    {
        using var bmp = new SKBitmap((int)(page == Pages.Count ? 210 : width) * 5, 1485);
        using var cv = new SKCanvas(bmp);
        cv.Scale(5);
        Draw(cv, page);
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 95);
        return data.ToArray();
    }

    public static byte[] Combine(List<(string name, byte[] bytes)> files)
    {
        using var pdf = new PdfDocument();
        foreach (var (name, bytes) in files)
        {
            using var input = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
            var start = pdf.PageCount;
            foreach (var page in input.Pages)
                pdf.AddPage(page);
            pdf.Outlines.Add(name, pdf.Pages[start], true);
        }

        using var stream = new MemoryStream();
        pdf.Save(stream, false);
        return stream.ToArray();
    }

    public void Dispose()
    {
        ink.Dispose();
        pen.Dispose();
        face.Dispose();
    }
}
