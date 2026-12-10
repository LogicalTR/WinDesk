using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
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
        check(panel.Footer?.Height == 42, "Empty footer stays visible");
        var first = new Note { Text = "Müşteriye teklifi gönder", Due = DateTimeOffset.Now.AddMinutes(30), Color = "#FFBF47" };
        app.PutNote(first);
        app.PutNote(new Note { Text = "Kargoyu takip et", Due = DateTimeOffset.Now.AddHours(2) });
        app.PutNote(new Note { Text = "Toplantı notlarını düzenle", Color = "#BAA4FF" });
        app.PutNote(new Note { Text = "Dördüncü satır", Created = DateTimeOffset.Now.AddDays(-1) });
        await Task.Delay(300);
        check(panel.Height == 222 && panel.Footer?.Height == 132, "List stops growing at three rows");
        Capture(panel, directory, "notes");
        panel.Expand();
        await Task.Delay(240);
        panel.Measure(new Size(panel.Width, panel.Height));
        panel.Arrange(new Rect(0, 0, panel.Width, panel.Height));
        check(panel.Height > 222 && panel.Footer?.ActualHeight == 132, "Footer remains during expansion");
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
        app.Snooze(late, 10);
        check(!app.Windows.OfType<NoteWindow>().Any() && app.ActiveNotes.First().SnoozedUntil > DateTimeOffset.Now, "Snooze dismisses alarm");
        var next = app.ActiveNotes.First() with { Floating = true };
        app.PutNote(next);
        check(app.Windows.OfType<NoteWindow>().Single().Pending == 0, "Detached note is a separate window");
        app.Complete(next);
        check(!app.Windows.OfType<NoteWindow>().Any() && app.History.Single().Id == first.Id, "Completing moves note to history");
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
