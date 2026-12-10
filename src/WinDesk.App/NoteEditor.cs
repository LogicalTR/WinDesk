using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinDesk.Core;
using static WinDesk.App.ManagerWindow;

namespace WinDesk.App;

internal sealed class NoteEditor : Window
{
    private readonly TextBox _text = new() { Height = 92, MaxLength = 4000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly CheckBox _float = Option("Ayrı pencerede göster");
    private readonly CheckBox _top = Option("Her zaman üstte");
    private readonly CheckBox _remind = Option("Hatırlat");
    private readonly CheckBox _sound = Option("Uyarı sesi çal");
    private readonly RadioButton _relative = new() { Content = "Süre sonra", Foreground = Brushes.White };
    private readonly TextBox _hours = Field("0", "Saat");
    private readonly TextBox _minutes = Field("30", "Dakika");
    private readonly DatePicker _date = new() { Width = 150, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _time = Field("", "Saat ve dakika");
    private readonly TextBlock _error = new() { Foreground = Brush("#FFB6A8"), TextWrapping = TextWrapping.Wrap };
    private readonly Note _original;
    private readonly Func<Note, bool> _save;
    private string _color;

    private static CheckBox Option(string name) => new() { Content = name, Foreground = Brushes.White, Margin = new Thickness(0, 5, 12, 7) };
    private static TextBox Field(string value, string name)
    {
        var box = new TextBox { Text = value, Width = 78, ToolTip = name };
        System.Windows.Automation.AutomationProperties.SetName(box, name); return box;
    }

    internal NoteEditor(Note? note, Func<Note, bool> save)
    {
        _original = note ?? new Note { Text = "" }; _save = save; _color = _original.Color;
        Title = note == null ? "WinDesk · Yeni not" : "WinDesk · Notu düzenle";
        Width = 416; SizeToContent = SizeToContent.Height; MaxHeight = SystemParameters.WorkArea.Height - 20;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; ResizeMode = ResizeMode.NoResize;
        Background = Brush("#1B2230"); Foreground = Brushes.White; Topmost = true;
        var body = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        body.Children.Add(new TextBlock { Text = note == null ? "Yeni not" : "Notu düzenle", FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        _text.Text = _original.Text; body.Children.Add(_text);
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 7) };
        colors.Children.Add(new TextBlock { Text = "Not rengi", VerticalAlignment = VerticalAlignment.Center, Width = 78 });
        foreach (string color in new[] { "#73D9C3", "#FFD35A", "#FF955B", "#F69AB2", "#BAA4FF" })
        {
            var swatch = new RadioButton { Style = (Style)FindResource("ColorSwatch"), Background = Brush(color), IsChecked = _color == color };
            System.Windows.Automation.AutomationProperties.SetName(swatch, "Not rengi " + color);
            swatch.Checked += (_, _) => _color = color; colors.Children.Add(swatch);
        }
        body.Children.Add(colors);
        _float.IsChecked = _original.Floating; _top.IsChecked = _original.OnTop;
        var options = new WrapPanel(); options.Children.Add(_float); options.Children.Add(_top);
        _top.IsEnabled = _original.Floating;
        _float.Click += (_, _) => _top.IsEnabled = _float.IsChecked == true;
        body.Children.Add(options);
        body.Children.Add(new Border { Background = Brush("#3A485C"), Height = 1, Margin = new Thickness(0, 8, 0, 9) });
        _remind.IsChecked = _original.Reminder.HasValue;
        body.Children.Add(_remind);
        var timing = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var absolute = new RadioButton { Content = "Belirli saatte", Foreground = Brushes.White, Margin = new Thickness(28, 0, 0, 0) };
        modes.Children.Add(_relative); modes.Children.Add(absolute); timing.Children.Add(modes);
        var duration = new StackPanel { Orientation = Orientation.Horizontal };
        duration.Children.Add(_hours); duration.Children.Add(Unit("saat")); duration.Children.Add(_minutes); duration.Children.Add(Unit("dk"));
        var at = new StackPanel { Orientation = Orientation.Horizontal };
        var when = _original.Reminder?.LocalDateTime ?? DateTime.Now.AddMinutes(30);
        _date.SelectedDate = when.Date; _time.Text = when.ToString("HH:mm", CultureInfo.InvariantCulture);
        at.Children.Add(_date); at.Children.Add(Unit("Saat")); at.Children.Add(_time);
        timing.Children.Add(duration); timing.Children.Add(at);
        _sound.IsChecked = _original.Sound; _sound.Margin = new Thickness(0, 12, 0, 4);
        timing.Children.Add(_sound); body.Children.Add(timing);
        void Display()
        {
            timing.Visibility = _remind.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            duration.Visibility = _relative.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            at.Visibility = _relative.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
            _error.Text = "";
        }
        _relative.IsChecked = !_original.Reminder.HasValue; absolute.IsChecked = !_relative.IsChecked;
        _remind.Click += (_, _) => Display(); _relative.Checked += (_, _) => Display(); absolute.Checked += (_, _) => Display(); Display();
        body.Children.Add(_error);
        var ok = new Button { Content = "Kaydet", Style = (Style)FindResource("AccentButton"), Margin = new Thickness(0, 12, 0, 0) };
        ok.Click += (_, _) => SaveNote(); body.Children.Add(ok);
        Loaded += (_, _) => { _text.Focus(); _text.CaretIndex = _text.Text.Length; };
        PreviewKeyDown += (_, e) => {
            if (e.Key == Key.Escape && !_date.IsDropDownOpen) Close();
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; SaveNote(); }
        };
    }

    private static TextBlock Unit(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 15, 0) };

    private void SaveNote()
    {
        if (string.IsNullOrWhiteSpace(_text.Text)) { _error.Text = "Not metnini yazın."; return; }
        DateTimeOffset? due = null;
        bool preserve = false;
        if (_remind.IsChecked == true)
        {
            if (_relative.IsChecked == true)
            {
                if (!int.TryParse(_hours.Text, out int h) || !int.TryParse(_minutes.Text, out int m) ||
                    h is < 0 or > 87600 || m is < 0 or > 59 || h + m == 0)
                { _error.Text = "Saat 0–87600, dakika 0–59 olmalı. En az bir dakika seçin."; return; }
                due = DateTimeOffset.Now.AddMinutes(60 * h + m);
            }
            else
            {
                if (_date.SelectedDate is not DateTime day || !TimeOnly.TryParseExact(_time.Text.Trim(), new[] { "H:mm", "HH:mm" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
                { _error.Text = "Tarih seçin ve saati 14:30 biçiminde yazın."; return; }
                var local = day.Date.Add(clock.ToTimeSpan());
                if (TimeZoneInfo.Local.IsInvalidTime(local)) { _error.Text = "Seçilen yerel saat geçersiz."; return; }
                preserve = _original.Reminder?.LocalDateTime.ToString("yyyyMMddHHmm") == local.ToString("yyyyMMddHHmm");
                due = preserve ? _original.Due : new DateTimeOffset(local);
                if (!preserve && due <= DateTimeOffset.Now) { _error.Text = "İleri bir tarih ve saat seçin."; return; }
            }
        }
        if (_save(_original with { Text = _text.Text.Trim(), Color = _color, Due = due, SnoozedUntil = preserve ? _original.SnoozedUntil : null,
            Sound = _sound.IsChecked == true, Floating = _float.IsChecked == true, OnTop = _top.IsChecked == true })) Close();
    }
}
