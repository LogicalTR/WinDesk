using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinDesk.App;
using WinDesk.Core;

internal static class NoteTests
{
    internal static int RunIsolated(Action<bool, string> check, string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Use a fresh test directory.");
        var app = CloseDelayTests.CreateTestApp();
        app.LoadNotes(directory);
        app.RebuildPanels();
        app.Dispatcher.InvokeAsync(async () => {
            try { await Run(app, check, directory); app.Shutdown(0); }
            catch (Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        });
        return app.Run();
    }

    internal static async Task Run(App app, Action<bool, string> check, string directory)
    {
        Directory.CreateDirectory(directory);
        check(app.DesktopPanels.Count(p => p.Footer != null) == 1, "Only one notes footer");
        app.Workspace.Combine(app.Workspace.Panels.Select(p => p.Id), "Not testi");
        app.RebuildPanels();
        var panel = app.DesktopPanels.Single();
        panel.Hide();
        var footer = panel.Footer ?? throw new InvalidOperationException("Missing notes footer");
        check(footer.Height == 42, "Empty footer stays visible");
        var first = new Note { Text = "Müşteriye teklifi gönder", Due = DateTimeOffset.Now.AddMinutes(30), Color = "#FFBF47" };
        app.PutNote(first);
        app.PutNote(new Note { Text = "Kargoyu takip et", Due = DateTimeOffset.Now.AddHours(2) });
        app.PutNote(new Note { Text = "Toplantı notlarını düzenle", Color = "#BAA4FF" });
        app.PutNote(new Note { Text = "Dördüncü satır", Created = DateTimeOffset.Now.AddDays(-1) });
        await Task.Delay(300);
        check(panel.Height == 222 && footer.Height == 132, "List stops growing at three rows");
        Capture(panel, directory, "notes");
        var body = (DockPanel)footer.Child;
        var list = body.Children.OfType<ScrollViewer>().Single();
        var buttons = body.Children.OfType<DockPanel>().Single().Children.OfType<Button>();
        var toggle = buttons.Single(b => AutomationProperties.GetName(b) == "Daha fazla göster");
        var history = buttons.Single(b => AutomationProperties.GetName(b) == "Tamamlanan notlar");
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(toggle.Visibility == Visibility.Visible && list.ScrollableHeight > 0, "Four notes offer expansion and scrolling");
        Click(toggle);
        Capture(panel, directory, "notes-expanded");
        check(panel.Height == 252 && list.ScrollableHeight == 0 && AutomationProperties.GetName(toggle) == "Daha az göster",
            "Expanding shows all four notes and offers collapse");

        var workingArea = panel.WorkingAreaAt;
        panel.WorkingAreaAt = _ => new System.Drawing.Rectangle(0, 0, 800, 245);
        panel.UpdateSize();
        Capture(panel, directory, "notes-constrained");
        check(panel.Height <= 245 && body.TranslatePoint(new Point(), panel).Y >= 88 && list.ScrollableHeight > 0,
            "A short screen keeps both group headers accessible and the expanded list scrollable");
        panel.WorkingAreaAt = workingArea;
        panel.UpdateSize();
        Click(toggle);
        check(panel.Height == 222 && AutomationProperties.GetName(toggle) == "Daha fazla göster", "Collapsing restores the three-row preview");
        panel.Expand();
        await Task.Delay(240);
        panel.Measure(new Size(panel.Width, panel.Height));
        panel.Arrange(new Rect(0, 0, panel.Width, panel.Height));
        check(panel.Height > 222 && footer.ActualHeight == 132, "Footer remains during expansion");
        panel.Collapse();
        await Task.Delay(240);
        check(panel.Height == 222, "Footer remains after collapse");
        var late = first with { Due = DateTimeOffset.Now.AddMinutes(-12) };
        app.PutNote(late);
        await Task.Delay(150);
        var alarm = app.Windows.OfType<NoteWindow>().Single();
        check(alarm.Topmost && !alarm.ShowActivated && alarm.Item == late, "Overdue alarm appears without activating the app");
        Capture(panel, directory, "late");
        Capture((FrameworkElement)alarm.Content, directory, "alarm");
        Click(toggle);
        check(footer.Height == 42 + 98 + 3 * 30, "Expansion accounts for the taller reminder card");
        app.Snooze(late, 10);
        check(footer.Height == 162, "Snoozing keeps the list expanded at the new row heights");
        check(!app.Windows.OfType<NoteWindow>().Any() && app.ActiveNotes.First().SnoozedUntil > DateTimeOffset.Now, "Snooze dismisses alarm");
        var next = app.ActiveNotes.First() with { Floating = true };
        app.PutNote(next);
        check(app.Windows.OfType<NoteWindow>().Single().Pending == 0, "Detached note is a separate window");
        app.Complete(next);
        check(!app.Windows.OfType<NoteWindow>().Any() && app.History.Single().Id == first.Id, "Completing moves note to history");
        check(toggle.Visibility == Visibility.Collapsed, "The expand button disappears when only three notes remain");
        var store = new NoteStore(directory);
        check(store.Load(out _).Active().Count() == 3, "State survives reload");
        var editor = new NoteEditor(first, _ => false) { ShowActivated = false };
        editor.Show(); await Task.Delay(150);
        Capture((FrameworkElement)editor.Content, directory, "editor");
        editor.Close();
        var shortly = new Note { Text = "Yaklaşan hatırlatma", Due = DateTimeOffset.Now.AddMilliseconds(500) };
        app.PutNote(shortly);
        check(!app.Windows.OfType<NoteWindow>().Any(), "No premature alarm");
        await Task.Delay(1900);
        check(app.Windows.OfType<NoteWindow>().Single().Item == shortly, "Dispatcher timer delivers reminder");
        var earlier = new Note { Text = "Önceki", Due = DateTimeOffset.Now.AddMinutes(-15) };
        app.PutNote(earlier);
        var queued = app.Windows.OfType<NoteWindow>().Single();
        check(queued.Pending == 2 && queued.Item == earlier, "Simultaneous deadlines share one ordered alarm");
        app.Complete(earlier);
        check(app.Windows.OfType<NoteWindow>().Single().Item == shortly, "Next overdue note remains visible");
        app.Snooze(shortly, 5);
        var snoozed = app.ActiveNotes.First();
        app.TickNotes(snoozed.Reminder!.Value);
        check(app.Windows.OfType<NoteWindow>().Single().Item == snoozed, "Snoozed notification returns at its deadline");
        app.Complete(snoozed);
        app.Complete(app.ActiveNotes.Last());
        Click(history);
        check(toggle.Visibility == Visibility.Visible && footer.Height == 132, "Completed notes start with a three-row preview");
        Click(toggle);
        check(footer.Height == 162, "History can show all four completed notes");
        Click(history);
        check(toggle.Visibility == Visibility.Collapsed && footer.Height == 102, "Returning to two active notes hides the toggle");
        app.Workspace.Separate(app.Workspace.Stacks.Single().Id);
        app.RebuildPanels();
        check(app.DesktopPanels.Count(p => p.Footer != null) == 1, "Separating a stack keeps exactly one notes area");
    }

    private static void Capture(FrameworkElement control, string directory, string name)
    {
        if (control is DesktopPanel)
        {
            control.Measure(new Size(control.Width, control.Height));
            control.Arrange(new Rect(0, 0, control.Width, control.Height));
        }
        control.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)control.ActualWidth, (int)control.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(control);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
