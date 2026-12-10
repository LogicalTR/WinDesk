using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinDesk.Core;

public sealed record Note
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Text { get; init; }
    public string Color { get; init; } = "#73D9C3";
    public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? Due { get; init; }
    public DateTimeOffset? SnoozedUntil { get; init; }
    public DateTimeOffset? Completed { get; init; }
    public bool Sound { get; init; }
    public bool Floating { get; init; }
    public bool OnTop { get; init; } = true;
    public double? X { get; init; }
    public double? Y { get; init; }
    [JsonIgnore] public DateTimeOffset? Reminder => SnoozedUntil ?? Due;
    public bool IsDue(DateTimeOffset now) => Completed is null && Reminder <= now;
    public Note Snooze(DateTimeOffset now, int minutes) =>
        IsDue(now) && minutes > 0 ? this with { SnoozedUntil = now.AddMinutes(minutes) } : throw new ArgumentException("Hatırlatma ertelenemedi.");
}

public sealed class NoteBook
{
    public int Version { get; init; } = 1;
    public required List<Note> Notes { get; init; }
    public IEnumerable<Note> Active() => Notes.Where(n => n.Completed is null)
        .OrderBy(n => n.Reminder ?? DateTimeOffset.MaxValue).ThenByDescending(n => n.Created);

    public void Validate()
    {
        if (Version != 1 || Notes is null) throw new InvalidDataException("Not dosyasının biçimi desteklenmiyor.");
        var ids = new HashSet<Guid>();
        foreach (var note in Notes)
            if (note is null || note.Id == Guid.Empty || !ids.Add(note.Id) ||
                string.IsNullOrWhiteSpace(note.Text) || note.Text.Length > 4000 ||
                PanelModel.NormalizeColor(note.Color) != note.Color || note.Color is null ||
                (note.SnoozedUntil.HasValue && !note.Due.HasValue) ||
                !double.IsFinite(note.X ?? 0) || !double.IsFinite(note.Y ?? 0))
                throw new InvalidDataException("Not kaydı geçersiz.");
    }
}

public sealed class NoteStore(string directory)
{
    public string FilePath { get; } = Path.Combine(directory, "notes.json");
    public string BackupPath { get; } = Path.Combine(directory, "notes.bak");

    private static NoteBook Read(string path)
    {
        var data = JsonSerializer.Deserialize<NoteBook>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Not dosyası boş.");
        data.Validate();
        return data;
    }

    public NoteBook Load(out bool recovered)
    {
        recovered = false;
        try { return Read(FilePath); }
        catch (DirectoryNotFoundException) { return new() { Notes = new() }; }
        catch (FileNotFoundException) when (!File.Exists(BackupPath)) { return new() { Notes = new() }; }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FileNotFoundException)
        {
            if (!File.Exists(BackupPath)) throw;
            var backup = Read(BackupPath);
            if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".invalid-" + Guid.NewGuid().ToString("N"));
            Write(backup, false);
            recovered = true;
            return backup;
        }
    }

    public void Save(NoteBook data) => Write(data, true);

    private void Write(NoteBook data, bool rotate)
    {
        data.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temporary = FilePath + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, data);
            stream.Flush(true);
        }
        if (File.Exists(FilePath) && rotate) File.Replace(temporary, FilePath, BackupPath);
        else
        {
            if (rotate && !File.Exists(BackupPath)) File.Copy(temporary, BackupPath);
            File.Move(temporary, FilePath, true);
        }
    }
}
