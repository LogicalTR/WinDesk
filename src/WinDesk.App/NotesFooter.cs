using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinDesk.Core;
using static WinDesk.App.ManagerWindow;

namespace WinDesk.App;

internal sealed class NotesFooter : Border
{
    private const int PreviewRows = 3;
    private const double HeaderHeight = 42;
    private readonly DesktopPanel _owner;
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _list = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly List<ReminderCard> _cards = new();
    private readonly Button _history;
    private readonly Button _toggle;
    private bool _expanded;
    private double _previewHeight, _fullHeight;
    internal double RequestedHeight => _expanded ? _fullHeight : _previewHeight;
    internal void UseScrollTemplate(ControlTemplate template) => _list.Template = template;
    private bool _showHistory;
    private Guid? _firstDue;
    private static App Controller => App.CurrentApp;

    internal static Button ActionButton(string label, string hint, Action action)
    {
        var button = new Button { Content = label, ToolTip = hint, Padding = new Thickness(5, 2, 5, 2),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, MinWidth = 26, Height = 28 };
        AutomationProperties.SetName(button, hint);
        button.Click += (_, e) => { e.Handled = true; action(); };
        return button;
    }

    internal NotesFooter(DesktopPanel owner)
    {
        _owner = owner;
        BorderBrush = Brush("#435064"); BorderThickness = new Thickness(0, 1, 0, 0);
        Background = Brush("#151E2B"); CornerRadius = new CornerRadius(0, 0, 9, 9);
        Padding = new Thickness(9, 3, 9, 6);
        var body = new DockPanel();
        var header = new DockPanel { Height = 32 };
        var add = ActionButton("+", "Yeni not", () => Controller.EditNote());
        add.Foreground = Brush("#93E7D5"); add.FontSize = 19;
        DockPanel.SetDock(add, Dock.Right); header.Children.Add(add);
        _history = ActionButton("\uE81C", "Tamamlanan notlar", () => {
            _showHistory = !_showHistory; _list.ScrollToTop(); owner.RefreshFooter(DateTimeOffset.Now);
        });
        _history.FontFamily = new FontFamily("Segoe MDL2 Assets");
        DockPanel.SetDock(_history, Dock.Right); header.Children.Add(_history);
        _toggle = ActionButton("", "", () => {
            _expanded = !_expanded;
            _list.ScrollToTop();
            UpdateToggle();
            owner.UpdateSize(clampPosition: true);
        });
        _toggle.Foreground = Brush("#93E7D5");
        DockPanel.SetDock(_toggle, Dock.Right); header.Children.Add(_toggle);
        header.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,1 H15 V11 L11,15 H1 Z M10,15 V10 H15"),
            Stroke = Brush("#93E7D5"), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(7, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(new TextBlock { Text = "NOTLAR", VerticalAlignment = VerticalAlignment.Center,
            FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brush("#93E7D5"), Margin = new Thickness(7, 0, 0, 0) });
        DockPanel.SetDock(header, Dock.Top); body.Children.Add(header);
        _list.Content = _rows; body.Children.Add(_list); Child = body;
        Refresh(DateTimeOffset.Now);
        Height = RequestedHeight;
    }

    private void UpdateToggle()
    {
        bool canExpand = _fullHeight > _previewHeight;
        if (!canExpand) _expanded = false;
        _toggle.Visibility = canExpand ? Visibility.Visible : Visibility.Collapsed;
        _toggle.Content = new TextBlock { FontFamily = _history.FontFamily, Text = _expanded ? "\uE70E" : "\uE70D" };
        _toggle.ToolTip = _expanded ? "Daha az göster" : "Daha fazla göster";
        AutomationProperties.SetName(_toggle, (string)_toggle.ToolTip);
    }

    internal void Refresh(DateTimeOffset now)
    {
        var active = Controller.ActiveNotes.ToList();
        var first = active.FirstOrDefault(n => n.IsDue(now))?.Id;
        if (first != _firstDue) { if (first.HasValue) _showHistory = false; _firstDue = first; _list.ScrollToTop(); }
        _history.Content = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = _showHistory ? "\uE72B" : "\uE81C" };
        _history.ToolTip = _showHistory ? "Aktif notlara dön" : "Tamamlanan notlar";
        AutomationProperties.SetName(_history, (string)_history.ToolTip);
        _history.Foreground = Brush(_showHistory ? "#93E7D5" : "#A4AFC1");
        _rows.Children.Clear(); _cards.Clear();
        var notes = _showHistory ? Controller.History.ToList() : active;
        _previewHeight = _fullHeight = HeaderHeight;
        foreach (var note in notes)
        {
            FrameworkElement row;
            if (note.IsDue(now))
            {
                var card = new ReminderCard(note);
                _cards.Add(card); row = card;
            }
            else row = BuildRow(note, now);
            if (_rows.Children.Count < PreviewRows) _previewHeight += row.Height;
            _fullHeight += row.Height;
            _rows.Children.Add(row);
        }
        if (!Controller.NotesAvailable || _showHistory && notes.Count == 0)
        {
            _rows.Children.Add(new TextBlock { Text = Controller.NotesAvailable ? "Tamamlanan not yok" : "Not dosyası okunamadı",
                Foreground = Brush("#B9C5D6"), Margin = new Thickness(7, 4, 0, 0) });
            _previewHeight = _fullHeight = HeaderHeight + 28;
        }
        UpdateToggle();
    }

    internal void UpdateTimes(DateTimeOffset now)
    { foreach (var card in _cards) card.UpdateTime(now); }

    private FrameworkElement BuildRow(Note note, DateTimeOffset now)
    {
        var row = new DockPanel { Height = 30 };
        var color = Brush(note.Color);
        bool done = note.Completed.HasValue;
        var check = ActionButton(done ? "↶" : "○", done ? "Geri al" : "Tamamlandı", () => {
            if (done)
            {
                if (Controller.PutNote(note with { Completed = null, Due = null, SnoozedUntil = null }))
                { _showHistory = false; _owner.RefreshFooter(DateTimeOffset.Now); }
            }
            else Controller.Complete(note);
        });
        check.Foreground = color; check.FontSize = 17; check.Padding = new Thickness(0);
        row.Children.Add(check);
        var time = (note.Completed ?? note.Reminder)?.LocalDateTime;
        string label = time is DateTime t ? t.ToString(t.Date == now.LocalDateTime.Date ? "HH:mm" : "dd.MM HH:mm") : "↗";
        var right = ActionButton(label, done ? "Tamamlanma zamanı" : "Ayrı pencerede göster veya kapat", () => {
            if (!done) Controller.PutNote(note with { Floating = !note.Floating });
        });
        right.Foreground = done ? Brush("#A4AFC1") : color;
        right.FontSize = 12; right.IsHitTestVisible = !done; right.Focusable = !done;
        if (!done && time.HasValue)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new TextBlock { Text = "\uE7ED", FontFamily = new FontFamily("Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) });
            line.Children.Add(new TextBlock { Text = label }); right.Content = line;
        }
        DockPanel.SetDock(right, Dock.Right); row.Children.Add(right);
        var text = new TextBlock { Text = note.Text.ReplaceLineEndings(" "), TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, ToolTip = note.Text, Padding = new Thickness(3, 4, 2, 4),
            Background = Brushes.Transparent, Cursor = done ? Cursors.Arrow : Cursors.Hand };
        if (!done)
        {
            Point start = default;
            text.MouseLeftButtonDown += (_, e) => {
                e.Handled = true;
                if (e.ClickCount == 2) { Controller.EditNote(note); return; }
                start = e.GetPosition(text); text.CaptureMouse();
            };
            text.MouseLeftButtonUp += (_, e) => {
                if (!text.IsMouseCaptured) return;
                var end = e.GetPosition(text);
                var point = text.PointToScreen(end);
                text.ReleaseMouseCapture();
                if ((end - start).Length < SystemParameters.MinimumHorizontalDragDistance ||
                    new Rect(_owner.RenderSize).Contains(e.GetPosition(_owner))) return;
                var scale = VisualTreeHelper.GetDpi(text);
                Controller.PutNote(note with { Floating = true, X = point.X / scale.DpiScaleX - 25, Y = point.Y / scale.DpiScaleY - 15 });
            };
            var menu = new ContextMenu();
            var edit = new MenuItem { Header = "Düzenle" };
            edit.Click += (_, _) => Controller.EditNote(note); menu.Items.Add(edit);
            var pop = new MenuItem { Header = note.Floating ? "Ayrı pencereyi kapat" : "Ayrı pencerede göster" };
            pop.Click += (_, _) => Controller.PutNote(note with { Floating = !note.Floating }); menu.Items.Add(pop);
            text.ContextMenu = menu;
        }
        row.Children.Add(text);
        return row;
    }
}

internal sealed class ReminderCard : Border
{
    private readonly TextBlock _time = new() { Foreground = Brush("#FFC34B"), FontWeight = FontWeights.SemiBold };
    private readonly Note _note;
    private readonly int _pending;

    internal ReminderCard(Note note, int pending = 0)
    {
        _note = note; _pending = pending;
        Height = 98; CornerRadius = new CornerRadius(7); Padding = new Thickness(11, 8, 11, 7);
        Background = Brush("#2C2928"); BorderThickness = new Thickness(1.5);
        var amber = new SolidColorBrush(Color.FromRgb(255, 190, 60));
        BorderBrush = amber;
        if (SystemParameters.ClientAreaAnimation)
            amber.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(Color.FromRgb(153, 106, 40),
                TimeSpan.FromSeconds(1.3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        var body = new StackPanel();
        var heading = new StackPanel { Orientation = Orientation.Horizontal };
        heading.Children.Add(new TextBlock { Text = "\uE7ED", FontFamily = new FontFamily("Segoe MDL2 Assets"),
            Foreground = _time.Foreground, Margin = new Thickness(0, 2, 7, 0) });
        heading.Children.Add(_time); body.Children.Add(heading); UpdateTime(DateTimeOffset.Now);
        var title = new TextBlock { Text = note.Text.ReplaceLineEndings(" "), Foreground = Brushes.White, FontSize = 14,
            FontWeight = FontWeights.SemiBold, ToolTip = note.Text, Cursor = Cursors.Hand, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 5, 0, 8) };
        title.MouseLeftButtonDown += (_, e) => { e.Handled = true; App.CurrentApp.EditNote(note); };
        body.Children.Add(title);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var delay = new Button { Content = "10 dk ertele", Padding = new Thickness(10, 4, 10, 4), Background = Brush("#383638"), BorderBrush = Brush("#9F9B95") };
        delay.Click += (_, _) => App.CurrentApp.Snooze(note, 10);
        buttons.Children.Add(delay);
        var more = NotesFooter.ActionButton("⌄", "Erteleme süresi", () => { });
        var menu = new ContextMenu { PlacementTarget = more };
        foreach (int minutes in new[] { 5, 10, 15 })
        {
            var item = new MenuItem { Header = $"{minutes} dk ertele" };
            item.Click += (_, _) => App.CurrentApp.Snooze(note, minutes); menu.Items.Add(item);
        }
        more.Click += (_, _) => menu.IsOpen = true;
        buttons.Children.Add(more);
        var complete = new Button { Content = "Tamamlandı", FontWeight = FontWeights.SemiBold, Padding = new Thickness(11, 4, 11, 4),
            Background = Brush("#FFC34B"), BorderBrush = Brush("#FFC34B"), Foreground = Brush("#221C10") };
        complete.Click += (_, _) => App.CurrentApp.Complete(note);
        buttons.Children.Add(complete); body.Children.Add(buttons); Child = body;
    }

    internal void UpdateTime(DateTimeOffset now)
    {
        var when = _note.Reminder!.Value;
        var span = now - when;
        string late = span.TotalMinutes < 1 ? "Şimdi" : span.TotalHours < 1 ? $"{span.Minutes} dk geçti" :
            span.TotalDays < 1 ? $"{span.Hours} sa geçti" : $"{span.Days} gün geçti";
        string label = $"{when.LocalDateTime:HH:mm}    {late}" + (_pending > 1 ? $"    +{_pending - 1} uyarı" : "");
        if (_time.Text != label) _time.Text = label;
    }
}
