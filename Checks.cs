static class Checks
{
    public static void Run(string folder)
    {
        void Check(bool ok, string message)
        {
            if (!ok)
                throw new Exception(message);
            Console.WriteLine("OK " + message);
        }

        Check(Import.FormatReferences(["R1", "R2", "R3"]) == "R1-R3", "Consecutive references");
        Check(Import.FormatReferences(["R1", "R3", "R4"]) == "R1, R3, R4", "Nonconsecutive references");
        Check(Import.FormatReferences(["R1", "C2", "R3"]) == "R1, C2, R3", "Mixed reference prefixes");
        Check(Import.FormatReferences(["R1", "R2"]) == "R1, R2", "Pair of references");

        var prefs = XElement.Load(Path.Combine(AppContext.BaseDirectory, "defaults.xml"));
        var p = Read(Path.Combine(folder, "TEST.docGOST"));
        var sample = Read("source/TEST.v2.DocGOST");
        for (int i = 0; i < 5; i++)
        {
            var rows = p.Doc(i).Elements("Row").ToArray();
            var expected = sample.Doc(i).Elements("Row").ToArray();
            Check(rows.Length == expected.Length, Names[i] + " " + rows.Length);
            for (int j = 0; j < rows.Length; j++)
                foreach (var a in expected[j].Attributes())
                {
                    var k = a.Name.LocalName;
                    var v = k == "designation" ? Code(a.Value) : a.Value;
                    if (rows[j].A(k) != v)
                        throw new Exception("Diff " + i + " " + j + " " + k + " " + rows[j].A(k) + " / " + v);
                }
        }

        var recoveryDir = Directory.CreateDirectory(Path.Combine(folder, "restore-tests")).FullName;
        var testPath = Path.Combine(recoveryDir, "demo.DocGOST");
        var prefPath = Path.Combine(recoveryDir, "settings-test.xml");
        Workspace Session()
        {
            var session = new Workspace { PreferencesFile = prefPath, Preferences = File.Exists(prefPath) ? XElement.Load(prefPath) : new XElement(prefs) };
            session.Reset(new XElement(p), testPath);
            return session;
        }
        var first = Session();
        Check(!first.Autosave(), "Untouched document not autosaved");
        first.Project.SetAttributeValue("example", Guid.NewGuid());
        Check(first.Autosave() && !first.Autosave(), "Autosave only after changes");
        var restart = Session();
        Check(restart.CanRestore(), "Recovery after interruption");
        restart.HideCopy();
        Check(!Session().CanRestore() && File.Exists(first.Recovery), "Hidden copy retained without repeated prompt");
        restart.Project.SetAttributeValue("example", Guid.NewGuid() + "-new");
        restart.Autosave();
        var next = Session();
        Check(next.CanRestore(), "Newer copy remains eligible");
        next.Restore();
        Check(next.Dirty && XNode.DeepEquals(next.Project, restart.Project), "Restore exact changes");
        next.FinishSession();
        Check(!Session().CanRestore(), "Normal close suppresses prompt");
        var xml = Path.Combine(folder, "roundtrip.DocGOST");
        Save(p, xml);
        Check(XNode.DeepEquals(p, Read(xml)), "XML");
        var path = Directory.GetFiles(Path.Combine(folder, "board"), "*.kicad_pro").Single();
        var scan = Import.Scan(path);
        string[] wanted = ["Reference", "NAME", "DOC", "COMMENT", "Value"];
        Check(wanted.All(k => scan.Fields.Contains(k)), "BOM property list");
        var selection = new XElement("KiCadBom", new XAttribute("project", Path.GetFileName(path)), new XAttribute("reference", "Reference"), new XAttribute("componentName", "NAME"), new XAttribute("document", "DOC"), new XAttribute("note", "Value"), new XAttribute("supplier", ""));
        var mapped = Import.Build(scan, new XElement("Profile", new XAttribute("name", "Test")), prefs, selection).First();
        var c7 = mapped.Child("Parts").Elements().Single(e => e.A("id") == "C7");
        Check(c7.A("name") == "GRM188R71E105KA12D" && c7.A("document") == "Murata" && c7.A("note") == "1u" && c7.A("supplier") == "", "BOM selection");
        var importOptions = new XElement("ImportOptions", new XAttribute("number", "АБВГ.468361.003"), new XAttribute("pcb", "ЯМУИ.758724.001"));
        var supplierMap = new XElement(selection);
        supplierMap.SetAttributeValue("supplier", "DOC");
        var without = Import.Build(scan, new XElement("Profile"), prefs, supplierMap, importOptions).First();
        Check(!without.Config(1).B("exportEnabled", true) && without.Config(0).B("exportEnabled"), "Two-layer PCB unchecked");
        Check(Enumerable.Range(0, 5).All(i => without.Graph(i, "2").A("value") == (i == 1 ? "ЯМУИ.758724.001" : "АБВГ.468361.003" + Codes[i])) && Enumerable.Range(1, 4).All(i => without.Graph(i, "25").A("value") == "АБВГ.468361.003"), "All project and PCB stamps");
        Check(without.Doc(0).Elements().Single(r => r.A("origin") == "pcb").A("designation") == "ЯМУИ.758724.001", "Board designation");
        XElement FindRow(XElement project, int i) => project.Doc(i).Elements().Single(r => r.A("origin") == "C7");
        Check(!FindRow(without, 0).A("name").Contains("Murata") && !FindRow(without, 2).A("name").Contains("Murata") && FindRow(without, 3).A("supplier") == "Murata", "Supplier in VP only");
        importOptions.SetAttributeValue("appendSupplier", true);
        scan.Variables["TestNumber"] = "НОМЕ.123456.001";
        importOptions.SetAttributeValue("numberField", "TestNumber");
        var withSupplier = Import.Build(scan, new XElement("Profile"), prefs, supplierMap, importOptions).First();
        Check(FindRow(withSupplier, 0).A("name").EndsWith(" Murata") && FindRow(withSupplier, 2).A("name").EndsWith(" Murata") && !FindRow(withSupplier, 3).A("name").Contains("Murata") && FindRow(withSupplier, 3).A("supplier") == "Murata", "Supplier in both captions and VP column");
        foreach (var change in Import.Diff(without, withSupplier).ToArray())
            change.Apply();
        Check(without.Graph(2, "2").A("value") == "НОМЕ.123456.001ПЭ3" && without.Graph(1, "25").A("value") == "НОМЕ.123456.001", "Variable designation on reimport");
        var assembly = without.Doc(0).Elements("Row").First();
        Check(assembly.A("name") == "Сборочный чертёж" && assembly.A("designation") == "НОМЕ.123456.001СБ" && assembly.A("section") == "1", "Assembly drawing on import");
        var previous = new XElement(without);
        previous.Doc(0).Elements("Row").First().Remove();
        foreach (var change in Import.Diff(previous, without).ToList())
            change.Apply();
        Check(previous.Doc(0).Elements("Row").First().A("origin") == "AssemblyDrawing", "Assembly drawing backfill");
        previous.Doc(0).Elements("Row").First().Attribute("origin").Remove();
        foreach (var change in Import.Diff(previous, without).ToList())
            change.Apply();
        Check(previous.Doc(0).Elements("Row").Count(e => e.A("designation").EndsWith("СБ")) == 1, "No duplicate manual assembly drawing");
        var mappedPath = Path.Combine(folder, "mapped.DocGOST");
        Save(mapped, mappedPath);
        Check(XNode.DeepEquals(Read(mappedPath).Element("KiCadBom"), selection), "BOM saved selection");
        selection.SetAttributeValue("componentName", "Value");
        selection.SetAttributeValue("note", "COMMENT");
        var changedMap = Import.Build(scan, new XElement("Profile"), prefs, selection).First();
        var remapped = changedMap.Child("Parts").Elements().Single(e => e.A("id") == "C7");
        Check(remapped.A("name") == "1u" && remapped.A("note") == "", "BOM remap empty comment");
        var board = Import.Load(path, new XElement("Profile"), prefs).First();
        Save(board, Path.Combine(folder, "board.DocGOST"));
        Check(board.Element("Parts").Elements().Count() == 32 && board.Element("Parts").Elements().Count(e => e.B("dnp")) == 13, "KiCad 32 / DNP 13");
        var incoming = new XElement(board);
        var changed = incoming.Doc(2).Elements().First(e => e.A("origin") == "FB1-FB12");
        changed.SetAttributeValue("baseline", "updated");
        changed.SetAttributeValue("name", "updated");
        var manual = board.Doc(2).Elements().First(e => e.A("origin") == "FB1-FB12");
        manual.SetAttributeValue("edited", true);
        var conflict = Import.Diff(board, incoming).Single();
        Check(conflict.Conflict && manual.A("name") != "updated", "Conflict");
        var old = Path.Combine(folder, "roundtrip.DocGOST");
        Save(board, old, true);
        Check(XNode.DeepEquals(p, Read(old + ".bak")), "backup");
        Save(p, old);
        Check(!Import.Diff(board, new XElement(board)).Any(), "repeat");
        var ad = Path.Combine(folder, "sample.PrjPcb");
        File.WriteAllText(ad, "[Document1]\nDocumentPath=sample.SchDoc\n[ProjectVariant1]\nDescription=Резерв\nVariation1=Designator=R1|UniqueId=A|Kind=1\n");
        File.WriteAllText(Path.Combine(folder, "sample.SchDoc"), "|RECORD=1|CURRENTPARTID=1|RECORD=34|TEXT=R1|NAME=Designator|RECORD=41|TEXT=10k|NAME=Comment|");
        var variants = Import.Load(ad, new XElement("Profile"), prefs);
        Check(variants.Count == 2 && variants[0].Doc(2).HasElements && !variants[1].Doc(2).HasElements, "Altium synthetic");
        var exact = New();
        for (int j = 0; j < 52; j++)
            exact.Doc(2).Add(new XElement("Row"));
        using var check = new Layout(exact, 2);
        check.Plan();
        Check(check.Pages.Count == 2, "Exact page boundary");
        exact.Config(2).SetAttributeValue("nextBottom", 29);
        try
        {
            check.Plan();
            throw new Exception("Invalid reserves accepted");
        }
        catch (InvalidDataException)
        {
            Check(true, "Invalid reserves");
        }

        var schematic = Path.Combine(folder, "sample.SchDoc");
        var records = File.ReadAllText(schematic).Replace("|RECORD=", "\n|RECORD=").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        File.Delete(schematic);
        using (var root = OpenMcdf.RootStorage.Create(schematic))
        using (var stream = root.CreateStream("FileHeader"))
        using (var writer = new BinaryWriter(stream))
        {
            foreach (var record in records)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(record + "\0");
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
        }

        var ole = Import.Load(ad, new XElement("Profile"), prefs);
        Check(ole.Count == 2 && ole[0].Child("Parts").Element("Part").A("name") == "10k" && ole[1].Child("Parts").Element("Part").B("dnp"), "Altium OLE synthetic");
        var files = new List<(string, byte[])>();
        foreach (var project in new[]
        {
            p,
            sample,
            board
        }

        )
        {
            for (int i = 0; i < 5; i++)
            {
                using var l = new Layout(project, i);
                l.Plan();
                var data = l.Render();
                Console.WriteLine(Names[i] + " " + l.Count + " " + string.Join(",", l.Warnings.Distinct().Take(2)));
                if (project == p)
                {
                    files.Add((Names[i], data));
                    File.WriteAllBytes(Path.Combine(folder, "new" + i + ".pdf"), data);
                }
            }
        }

        File.WriteAllBytes(Path.Combine(folder, "all.pdf"), Layout.Combine(files));
        // The archive contains two sets of signatories for one bill of materials.
        var second = new XElement(p);
        foreach (var doc in new[]
        {
            0,
            2,
            3
        }

        )
        {
            foreach (var (key, val) in new[]
            {
                ("2", "ЯМУИ.468361.003" + Codes[doc]),
                ("11a", "Елисеев"),
                ("11b", "Плясунов"),
                ("11d", "Черепнева"),
                ("11e", "Ажовков"),
                ("9", "АО \"Октава\"")
            }

            )
                second.Graph(doc, key).SetAttributeValue("value", val);
            using var view = new Layout(second, doc);
            view.Plan();
            File.WriteAllBytes(Path.Combine(folder, "second" + doc + ".pdf"), view.Render());
        }

        Save(second, Path.Combine(folder, "second.DocGOST"));
        var t = New();
        var c = t.Config(0);
        c.SetAttributeValue("firstTop", 1);
        c.SetAttributeValue("firstBottom", 2);
        c.SetAttributeValue("wrap", "NextRow");
        for (int j = 0; j < 19; j++)
            t.Doc(0).Add(new XElement("Row"));
        t.Doc(0).Add(new XElement("Note", "Пример"));
        using var a1 = new Layout(t, 0);
        a1.Plan();
        Check(a1.Pages.Count == 2 && a1.Pages[1][0].Note, "Notes");
        t.Doc(0).Elements("Note").Remove();
        t.Doc(0).Elements("Row").Last().SetAttributeValue("name", string.Join("\n", Enumerable.Repeat("X", 6)));
        a1.Plan();
        Check(a1.Pages.Count == 2 && a1.Pages[1][0].Text[4] == "X", "Continuation");
        t.Graph(0, "1a").SetAttributeValue("value", new string('Ш', 300));
        try
        {
            a1.Plan();
            throw new Exception("Overflow");
        }
        catch (InvalidDataException)
        {
            Check(true, "Title");
        }
    }
}
