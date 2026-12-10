using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using WinDesk.Core;

namespace WinDesk.App;

public partial class App
{
    private NoteStore _noteStore = null!;
    private readonly DispatcherTimer _noteTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<Guid, NoteWindow> _floating = new();
    private readonly Dictionary<Guid, NoteEditor> _editors = new();
    private NoteWindow? _alarm;
    private NoteBook _book = new() { Notes = new() };
    internal bool NotesAvailable { get; private set; }
    internal IEnumerable<Note> ActiveNotes => _book.Active();
    internal IEnumerable<Note> History => _book.Notes.Where(n => n.Completed.HasValue).OrderByDescending(n => n.Completed);
    private DateTimeOffset? _nextReminder;
    private DateTimeOffset _lastTick;
    private HashSet<Guid> _ringing = new();

    internal void LoadNotes(string directory)
    {
        _noteStore = new NoteStore(directory);
        try
        {
            _book = _noteStore.Load(out bool recovered);
            NotesAvailable = true;
            if (recovered) MessageBox.Show("Notlar son yedekten kurtarıldı. Önceki dosya saklandı.", "WinDesk");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            ShowError("Notlar okunamadı · Dosyanız korunuyor", ex);
        }
        _noteTimer.Tick += (_, _) => TickNotes(DateTimeOffset.Now);
        _noteTimer.Start();
    }

    internal void TickNotes(DateTimeOffset now)
    {
        if (now >= _nextReminder || now < _lastTick || now.LocalDateTime.Date != _lastTick.LocalDateTime.Date)
            RefreshNotes(now);
        else if (_alarm != null || _floating.Count != 0)
        {
            foreach (var panel in DesktopPanels) panel.Footer?.UpdateTimes(now);
            foreach (var window in _floating.Values) window.UpdateTime(now);
            _alarm?.UpdateTime(now);
        }
        _lastTick = now;
    }

    internal bool PutNote(Note note)
    {
        var notes = _book.Notes.ToList();
        int index = notes.FindIndex(n => n.Id == note.Id);
        if (index < 0) notes.Add(note); else notes[index] = note;
        return CommitNotes(new NoteBook { Notes = notes });
    }

    private bool CommitNotes(NoteBook next)
    {
        if (!NotesAvailable) return false;
        try { _noteStore.Save(next); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { ShowError("Not kaydedilemedi", ex); return false; }
        _book = next;
        RefreshNotes(DateTimeOffset.Now);
        return true;
    }

    internal void Complete(Note note) => PutNote(note with { Completed = DateTimeOffset.Now });
    internal void Snooze(Note note, int minutes)
    {
        var now = DateTimeOffset.Now;
        if (note.IsDue(now)) PutNote(note.Snooze(now, minutes));
    }

    internal void EditNote(Note? note = null)
    {
        if (!NotesAvailable) { MessageBox.Show("Not dosyası okunamadı. Ayarlar üzerinden bir yedek geri yükleyin.", "WinDesk"); return; }
        var id = note?.Id ?? Guid.Empty;
        if (_editors.TryGetValue(id, out var open)) { open.WindowState = WindowState.Normal; open.Activate(); return; }
        var editor = new NoteEditor(note, updated =>
        {
            if (note != null && !_book.Notes.Contains(note))
            {
                MessageBox.Show("Bu not değişti. Son hâlini açıp tekrar deneyin.", "WinDesk");
                return false;
            }
            return PutNote(updated);
        });
        _editors[id] = editor;
        editor.Closed += (_, _) => _editors.Remove(id);
        editor.Show();
        editor.Activate();
    }

    private void RefreshNotes(DateTimeOffset now)
    {
        var active = ActiveNotes.ToList();
        var due = active.Where(n => n.IsDue(now)).ToList();
        _nextReminder = active.FirstOrDefault(n => n.Reminder > now)?.Reminder;
        if (due.Any(n => n.Sound && !_ringing.Contains(n.Id))) System.Media.SystemSounds.Exclamation.Play();
        _ringing = due.Select(n => n.Id).ToHashSet();
        foreach (var panel in DesktopPanels) panel.RefreshFooter(now);

        // Queue simultaneous alarms in deadline order, without overlapping popups.
        var first = due.FirstOrDefault();
        if (_alarm?.Item != first || (_alarm?.Pending ?? 0) != due.Count)
        {
            _alarm?.Dismiss();
            _alarm = first == null ? null : new NoteWindow(first, due.Count);
            _alarm?.Show();
        }
        var detached = active.Where(n => n.Floating && !n.IsDue(now)).ToDictionary(n => n.Id);
        foreach (var pair in _floating.ToArray())
        {
            if (detached.TryGetValue(pair.Key, out var note) && pair.Value.Item == note) continue;
            pair.Value.Dismiss();
            _floating.Remove(pair.Key);
        }
        foreach (var note in detached.Values)
        {
            if (_floating.ContainsKey(note.Id)) continue;
            var window = new NoteWindow(note, 0, _floating.Count);
            _floating.Add(note.Id, window);
            window.Show();
        }
        _lastTick = now;
    }
}
