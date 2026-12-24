partial class Editor
{
    static void Capture(Window dlg, string path)
    {
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)dlg.Bounds.Width, (int)dlg.Bounds.Height));
        bitmap.Render(dlg);
        bitmap.Save(path);
    }

    public async Task Smoke(string file)
    {
        if (file == "about")
        {
            foreach (var dark in new[] { false, true })
            {
                Pref.SetAttributeValue("dark", dark);
                ApplyTheme();
                var task = About();
                await Task.Delay(350);
                var dlg = OwnedWindows.Single();
                if (!dlg.GetVisualDescendants().OfType<TextBlock>().Any(x => x.Text == "Версия " + ProductVersion))
                    throw new Exception("Missing version");
                if (!dlg.GetVisualDescendants().OfType<TextBlock>().Any(x => x.Text == Author))
                    throw new Exception("Missing author");
                Capture(dlg, dark ? "about-dark.png" : "about-light.png");
                dlg.Close();
                await task;
            }
            return;
        }
        if (file.EndsWith(".kicad_pro"))
        {
            var source = Import.Scan(file);
            var profile = Pref.Find("Profile", "name", "KiCad");
            foreach (bool second in new[] { false, true })
            {
                var choice = ChooseBom(source, profile);
                await Task.Delay(400);
                var dlg = OwnedWindows.Single();
                var controls = dlg.GetVisualDescendants().OfType<ComboBox>().ToList();
                if (controls.Count != 5)
                    throw new Exception("Five BOM controls expected");
                string[] expected = ["Reference", "NAME", "DOC", "COMMENT"];
                for (int k = 0; k < 4; k++)
                {
                    if (!second)
                        controls[k].SelectedItem = expected[k];
                    if (controls[k].SelectedItem?.ToString() != expected[k])
                        throw new Exception("BOM selection " + k);
                }
                if (!second)
                {
                    using var bmp = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)dlg.Bounds.Width, (int)dlg.Bounds.Height));
                    bmp.Render(dlg);
                    bmp.Save("bom.png");
                }
                dlg.Close(true);
                var mapping = await choice;
                var optionsTask = ChooseImportOptions(source, profile);
                await Task.Delay(350);
                var optionsDlg = OwnedWindows.Single();
                var numbers = optionsDlg.GetVisualDescendants().OfType<TextBox>().Where(t => t.Tag is "number" or "pcb").ToList();
                var supplier = optionsDlg.GetVisualDescendants().OfType<CheckBox>().Single();
                if (!second)
                {
                    numbers[0].Text = "АБВГ.123456.000";
                    numbers[1].Text = "АБВГ.123456.001";
                    supplier.IsChecked = true;
                }
                else if (numbers[0].Text != "АБВГ.123456.000" || numbers[1].Text != "АБВГ.123456.001" || supplier.IsChecked != true)
                    throw new Exception("Options not restored");
                await Task.Delay(100);
                Capture(optionsDlg, "numbers.png");
                optionsDlg.Close(true);
                var options = await optionsTask;
                w.Reset(Import.Build(source, profile, Pref, mapping, options).First(), "");
                Refresh();
                if (P.Config(1).B("exportEnabled", true))
                    throw new Exception("Board enabled");
                var settingsTask = PageSettings();
                await Task.Delay(350);
                var pageDlg = OwnedWindows.Single();
                Capture(pageDlg, "pages.png");
                pageDlg.Close(false);
                await settingsTask;
            }
            return;
        }
        var openingTask = OpenPath(file);
        for (int t = 0; t < 100 && !openingTask.IsCompleted; t++)
        {
            await Task.Delay(50);
            var prompt = OwnedWindows.FirstOrDefault();
            if (prompt != null)
            {
                prompt.Close(true);
                break;
            }
        }

        await openingTask.WaitAsync(TimeSpan.FromSeconds(10));
        if (!IsEffectivelyEnabled || OwnedWindows.Any() || D.Elements("Row").Count() == 0)
            throw new Exception("Editor blocked after open");
        var firstCell = table.Children.OfType<StackPanel>().SelectMany(panel => panel.Children).OfType<TextBox>().First();
        firstCell.Focus();
        firstCell.Text = "Проверка";
        await Task.Delay(50);
        if (D.Elements("Row").First().A("format") != "Проверка")
            throw new Exception("Edit failed " + D.Elements("Row").First() + " " + firstCell.Text);
        History(true);
        if (D.Elements("Row").Count() > BatchSize)
        {
            Page(1);
            await Task.Delay(50);
            if (offset != BatchSize)
                throw new Exception("Pagination failed");
            Page(-1);
        }

        await Task.Delay(350);
        using var target = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
        target.Render(this);
        target.Save("smoke.png");
        foreach (bool dark in new[] { true, false })
        {
            Pref.SetAttributeValue("dark", dark);
            ApplyTheme();
            await Task.Delay(250);
            var label = dark ? "dark" : "light";
            Capture(this, label + ".png");
            var pageTask = PageSettings();
            await Task.Delay(250);
            var settingsWindow = OwnedWindows.Single();
            Capture(settingsWindow, label + "-dialog.png");
            settingsWindow.Close(false);
            await pageTask;
        }
        for (index = 0; index < 5; index++)
        {
            Refresh();
            int n = D.Elements("Row").Count();
            Insert(false);
            History(true);
            if (D.Elements("Row").Count() != n)
                throw new Exception("Undo failed");
        }

        index = 0;
        Refresh();
        w.Saved = P.ToString(SaveOptions.DisableFormatting);
    }
}
