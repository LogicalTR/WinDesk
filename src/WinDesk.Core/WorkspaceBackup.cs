using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace WinDesk.Core;

// Only private shell links travel with a backup, never their target documents.
public sealed class WorkspaceBackup
{
    public required int Version { get; init; }
    public required Workspace Layout { get; init; }
    public required NoteBook Notebook { get; init; }
    public required Dictionary<string, byte[]> Links { get; init; }

    public static void Export(string path, Workspace layout, NoteBook notebook, string directory)
    {
        layout.Validate(); notebook.Validate();
        var links = new Dictionary<string, byte[]>();
        foreach (var item in layout.Panels.SelectMany(p => p.Items))
        {
            var owned = item.OwnedShortcutPath;
            if (owned.Length == 0 || links.ContainsKey(owned)) continue;
            if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(owned)), Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase)
                || Path.GetExtension(owned).ToLowerInvariant() is not (".lnk" or ".url"))
                throw new InvalidDataException("Kısayol özel WinDesk klasöründe değil.");
            links.Add(owned, File.ReadAllBytes(owned));
        }
        var backup = new WorkspaceBackup { Version = 1, Layout = layout, Notebook = notebook, Links = links };
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { JsonSerializer.Serialize(output, backup); output.Flush(true); }
        File.Move(temporary, path, true);
    }

    public static WorkspaceBackup Read(string path)
    {
        using var stream = File.OpenRead(path);
        var backup = JsonSerializer.Deserialize<WorkspaceBackup>(stream);
        if (backup is not { Version: 1, Layout: not null, Notebook: not null, Links: not null })
            throw new InvalidDataException("WinDesk yedeği geçersiz.");
        backup.Layout.Validate();
        backup.Notebook.Validate();
        foreach (var item in backup.Layout.Panels.SelectMany(p => p.Items).Where(i => i.OwnedShortcutPath.Length > 0))
            if (Path.GetExtension(item.OwnedShortcutPath).ToLowerInvariant() is not (".lnk" or ".url") ||
                !backup.Links.TryGetValue(item.OwnedShortcutPath, out var data) || data is not { Length: > 0 })
                throw new InvalidDataException("Yedekte kısayol eksik.");
        return backup;
    }

    public void RestoreLinks(string directory)
    {
        foreach (var item in Layout.Panels.SelectMany(p => p.Items).Where(i => i.OwnedShortcutPath.Length > 0))
        {
            var bytes = Links[item.OwnedShortcutPath];
            var target = Path.Combine(directory, Convert.ToHexString(SHA256.HashData(bytes)) + Path.GetExtension(item.OwnedShortcutPath).ToLowerInvariant());
            Directory.CreateDirectory(directory);
            try { using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write); file.Write(bytes); }
            catch (IOException) when (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(bytes)) { }
            if (item.Path == item.OwnedShortcutPath) item.Path = target;
            item.OwnedShortcutPath = target;
        }
    }
}
