using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinDesk.Core;
using static WinDesk.App.ManagerWindow;

namespace WinDesk.App;

internal sealed class NoteWindow : Window
{
    internal Note Item { get; }
    internal int Pending { get; }
    private readonly ReminderCard? _card;
    private readonly TextBlock _time = new();
    private bool _dismissed;

    internal NoteWindow(Note note, int pending, int offset = 0)
    {
        Item = note; Pending = pending;
        Title = pending > 0 ? "WinDesk · Hatırlatma" : "WinDesk · Not";
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        ShowActivated = false; Topmost = pending > 0 || note.OnTop;
        AllowsTransparency = true; Background = Brushes.Transparent; Foreground = Brushes.White;
        Width = 334;
        var work = SystemParameters.WorkArea;
        if (pending > 0)
        {
            Content = _card = new ReminderCard(note, pending);
            Height = _card.Height; Left = work.Right - Width - 16; Top = work.Bottom - Height - 16;
        }
        else
        {
            var body = new DockPanel();
            var heading = new DockPanel { Height = 30, Cursor = Cursors.SizeAll, Background = Brushes.Transparent };
            var close = NotesFooter.ActionButton("×", "Listeye döndür", () => App.CurrentApp.PutNote(note with { Floating = false }));
            DockPanel.SetDock(close, Dock.Right); heading.Children.Add(close);
            var pin = NotesFooter.ActionButton(note.OnTop ? "Üstte ✓" : "Üstte", "Her zaman üstte", () => App.CurrentApp.PutNote(note with { OnTop = !note.OnTop }));
            DockPanel.SetDock(pin, Dock.Right); heading.Children.Add(pin);
            _time.Foreground = Brush(note.Color); _time.VerticalAlignment = VerticalAlignment.Center;
            heading.Children.Add(_time);
            heading.MouseLeftButtonDown += (_, e) => {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                DragMove();
                if (!_dismissed) App.CurrentApp.PutNote(note with { X = Left, Y = Top });
            };
            DockPanel.SetDock(heading, Dock.Top); body.Children.Add(heading);
            var done = NotesFooter.ActionButton("✓", "Tamamlandı", () => App.CurrentApp.Complete(note));
            done.Foreground = Brush("#93E7D5"); DockPanel.SetDock(done, Dock.Right); body.Children.Add(done);
            var text = new TextBlock { Text = note.Text, TextWrapping = TextWrapping.Wrap, FontSize = 15, FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand, ToolTip = "Düzenlemek için çift tıklayın" };
            text.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) App.CurrentApp.EditNote(note); };
            body.Children.Add(new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = new Border { Background = Brush("#1B2230"), CornerRadius = new CornerRadius(9), BorderBrush = Brush(note.Color),
                BorderThickness = new Thickness(4, 1, 1, 1), Padding = new Thickness(12, 6, 8, 10), Child = body };
            Height = 112;
            Left = note.X ?? work.Right - Width - 16;
            Top = note.Y ?? work.Top + 16 + offset * 120 % (int)Math.Max(1, work.Height - Height - 32);
            if (Left + Width < SystemParameters.VirtualScreenLeft + 32 || Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 32 ||
                Top < SystemParameters.VirtualScreenTop || Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 32)
            { Left = work.Right - Width - 16; Top = work.Top + 16; }
            UpdateTime(DateTimeOffset.Now);
        }
        Closing += (_, e) => {
            if (_dismissed || App.CurrentApp.IsExiting) return;
            e.Cancel = true;
            if (pending == 0) Dispatcher.BeginInvoke(() => { if (!_dismissed) App.CurrentApp.PutNote(note with { Floating = false }); });
        };
    }

    internal void UpdateTime(DateTimeOffset now)
    {
        _card?.UpdateTime(now);
        string label = Item.Reminder is DateTimeOffset time
            ? $"{time.LocalDateTime:HH:mm}  ·  {Math.Ceiling((time - now).TotalMinutes):0} dk kaldı" : "NOT";
        if (_time.Text != label) _time.Text = label;
    }

    internal void Dismiss() { _dismissed = true; Close(); }
}
