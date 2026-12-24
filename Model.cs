global using System.Xml.Linq;
global using System.Text.RegularExpressions;
global using System.Globalization;
global using static Model;
using Microsoft.Data.Sqlite;

static class Model
{
    public static readonly string[] Kinds = ["Specification", "PcbSpecification", "Perechen", "Vedomost", "VedomostNaNositelyakh"];
    public static readonly string[] Names = ["Спецификация", "Спецификация на ПП", "Перечень элементов", "Ведомость покупных изделий", "Ведомость документов на носителях данных"];
    public static readonly string[] Codes = ["", "", "ПЭ3", "ВП", "ВН"];
    public static readonly string[] Columns = ["format zone position designation name quantity note", "format zone position designation name quantity note", "designator name quantity note", "designator name kod document supplier supplierRef belongs quantityIzdelie quantityComplects quantityRegul quantityTotal note", "position designation name note"];
    public static string[] Fields(int i, XElement cfg) => Columns[i == 4 && cfg.B("likePE") ? 2 : i].Split();
    public static readonly Dictionary<string, string> Labels = new()
    {
        ["format"] = "Формат",
        ["zone"] = "Зона",
        ["position"] = "Поз.",
        ["designation"] = "Обозначение",
        ["name"] = "Наименование",
        ["quantity"] = "Кол.",
        ["note"] = "Примечание",
        ["designator"] = "Поз. обозначение",
        ["kod"] = "Код",
        ["document"] = "Документ",
        ["supplier"] = "Поставщик",
        ["supplierRef"] = "Ссылка поставщика",
        ["belongs"] = "Куда входит",
        ["quantityIzdelie"] = "На изделие",
        ["quantityComplects"] = "В комплекты",
        ["quantityRegul"] = "На регулир.",
        ["quantityTotal"] = "Всего",
        ["section"] = "Раздел"
    };
    public static readonly string[] Sections = ["", "Документация", "Комплексы", "Сборочные единицы", "Детали", "Стандартные изделия", "Прочие изделия", "Материалы", "Комплекты", "Программные изделия и базы данных"];
    public static string A(this XElement e, string k, string d = "") => e?.Attribute(k)?.Value ?? d;
    public static bool B(this XElement e, string k, bool d = false) => bool.TryParse(e.A(k), out var b) ? b : d;
    public static int N(this XElement e, string k, int d = 0) => int.TryParse(e.A(k), out var n) ? n : d;
    public static double Num(string s, double d) => double.TryParse(s?.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : d;
    public static XElement Child(this XElement e, string key)
    {
        if (e.Element(key) == null)
            e.Add(new XElement(key));
        return e.Element(key);
    }

    public static XElement Find(this XElement e, string tag, string attr, string key)
    {
        var x = e.Elements(tag).FirstOrDefault(t => t.A(attr) == key);
        if (x == null)
        {
            x = new XElement(tag, new XAttribute(attr, key));
            e.Add(x);
        }

        return x;
    }

    public static XElement Doc(this XElement p, int i) => p.Find("Document", "kind", Kinds[i]);
    public static XElement Config(this XElement p, int i) => p.Child("Settings").Child("Documents").Doc(i);
    public static XElement Stamp(this XElement p, int i) => p.Child("TitleBlocks").Find("TitleBlock", "document", Kinds[i]);
    public static XElement Graph(this XElement p, int i, string g) => p.Stamp(i).Find("Field", "graph", g);
    public static string Code(string s) => Regex.Replace(s.Trim(), @"(?<=\.\d{3})\s+(?=[А-ЯЁ]{1,4}\d{0,2}$)", "");
    public static XElement New()
    {
        var p = XElement.Parse("""<Project formatVersion="2"><Settings><WrapMode>MultiLineInCell</WrapMode><RowHeight>0</RowHeight><ReserveRows top="0" bottom="0"/><RegistrationList addToList="true" startingFromPage="1"/><Font source="" italic="true"><TableText>3.5</TableText><TableHeader>3.5</TableHeader><TitleBlockText>3.5</TitleBlockText><TitleBlockLarge>5</TitleBlockLarge><SectionHeader>3.5</SectionHeader></Font></Settings></Project>""");
        for (int i = 0; i < 5; i++)
        {
            var c = p.Config(i);
            c.SetAttributeValue("exportEnabled", true);
            c.SetAttributeValue("paper", i == 3 ? "A3Landscape" : "A4Portrait");
            c.SetAttributeValue("startPage", 1);
            p.Stamp(i);
            p.Doc(i);
        }

        return p;
    }

    public static XElement Read(string path)
    {
        using var fs = File.OpenRead(path);
        if (fs.ReadByte() == 83)
            return Legacy(path);
        var x = XElement.Load(path);
        if (x.Name.LocalName != "Project" || x.A("formatVersion") != "2")
            throw new InvalidDataException("Неизвестный формат проекта");
        foreach (var el in x.DescendantsAndSelf())
        {
            el.Name = el.Name.LocalName;
            el.Attributes().Where(a => a.IsNamespaceDeclaration).Remove();
        }

        foreach (var a in x.Descendants("Row").Attributes("designation").Concat(x.Descendants("Field").Where(f => f.A("graph") is "2" or "25").Attributes("value")))
            a.Value = Code(a.Value);
        return x;
    }

    public static void Save(XElement root, string path, bool backup = false, bool createOnly = false)
    {
        var x = new XElement(root);
        if (x.Name == "Project")
            foreach (var el in x.DescendantsAndSelf())
                el.Name = XNamespace.Get("https://docgost.local/schema/v2") + el.Name.LocalName;
        var tmp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var f = File.Create(tmp))
            {
                x.Save(f);
                f.Flush(true);
            }

            if (backup && File.Exists(path))
                File.Replace(tmp, path, path + ".bak");
            else
                File.Move(tmp, path, !createOnly);
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }

    public static XElement Legacy(string path)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        List<Dictionary<string, string>> Table(string name)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT * FROM [" + name + "] ORDER BY rowid";
            using var r = cmd.ExecuteReader();
            var list = new List<Dictionary<string, string>>();
            while (r.Read())
                list.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, k => r.IsDBNull(k) ? "" : r[k].ToString()));
            return list;
        }

        if (Path.GetExtension(path).ToLowerInvariant() is ".sgost" or ".ddgost")
        {
            var settings = new XElement("Preferences");
            foreach (var row in Table(path.EndsWith(".sgost", StringComparison.OrdinalIgnoreCase) ? "SettingsItem" : "DesignatorDescriptionItem"))
            {
                var v = row.Values.ToArray();
                settings.Add(new XElement(v.Length == 2 ? "Option" : "Group", new XAttribute("key", v[0]), new XAttribute("value", v[1]), new XAttribute("plural", v.ElementAtOrDefault(2) ?? "")));
            }

            return settings;
        }

        var p = New();
        string[] tables = ["SpecificationItem", "PcbSpecificationItem", "PerechenItem", "VedomostItem"];
        string[] stamps = ["specificationValue", "pcbSpecificationValue", "perechenValue", "vedomostValue"];
        var fields = Table("OsnNadpisItem");
        for (int i = 0; i < 4; i++)
        {
            foreach (var f in fields)
            {
                var g = f["grapha"];
                var v = f[stamps[i]];
                p.Graph(i, g).SetAttributeValue("value", g is "2" or "25" ? Code(v) : v);
            }

            foreach (var row in Table(tables[i]))
            {
                var el = new XElement("Row");
                foreach (var (key, v) in row)
                {
                    if (key == "id")
                        continue;
                    string k = key switch
                    {
                        "spSection" => "section",
                        "zona" => "zone",
                        "oboznachenie" => "designation",
                        "docum" => "document",
                        "isNameUnderlined" => "underlined",
                        _ => key
                    };
                    el.SetAttributeValue(k, k == "designation" ? Code(v) : k == "underlined" ? (v == "1" ? "true" : "false") : v);
                }

                p.Doc(i).Add(el);
            }
        }

        var s = p.Child("Settings");
        foreach (var r in Table("ParameterItem"))
        {
            var v = r["value"];
            switch (r["name"])
            {
                case "Variant":
                    s.SetElementValue("AltiumVariant", v);
                    break;
                case "isListRegistrChecked":
                    s.Element("RegistrationList").SetAttributeValue("addToList", v);
                    break;
                case "isStartFromSecondChecked":
                    for (int i = 0; i < 5; i++)
                        p.Config(i).SetAttributeValue("startPage", v == "true" ? 2 : 1);
                    break;
                default:
                    s.SetElementValue(r["name"] == "isPcbMultilayer" ? "IsPcbMultilayer" : r["name"], v);
                    break;
            }
        }

        return p;
    }
}
