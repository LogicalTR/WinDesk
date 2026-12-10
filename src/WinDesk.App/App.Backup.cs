using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using WinDesk.Core;

namespace WinDesk.App;

public partial class App
{
    internal void Backup(Window owner, bool restore)
    {
        const string filter = "WinDesk yedeği|*.windesk";
        if (_editors.Count > 0)
        {
            MessageBox.Show(owner, "Önce açık not düzenleyicilerini kaydedin veya kapatın.", "WinDesk");
            return;
        }
        var directory = Path.GetDirectoryName(_store.FilePath)!;
        var shortcuts = Path.Combine(directory, "Shortcuts");
        try
        {
            if (!restore)
            {
                var save = new SaveFileDialog { Filter = filter, FileName = $"WinDesk-{DateTime.Now:yyyyMMdd-HHmm}.windesk", DefaultExt = ".windesk" };
                if (save.ShowDialog(owner) != true) return;
                if (!string.Equals(Path.GetExtension(save.FileName), ".windesk", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Yedek dosyasının uzantısı .windesk olmalı.");
                WorkspaceBackup.Export(save.FileName, Workspace, _book, shortcuts);
                MessageBox.Show(owner, "Notlar, düzen ve kısayollar yedeklendi.", "WinDesk");
                return;
            }
            var open = new OpenFileDialog { Filter = filter };
            if (open.ShowDialog(owner) != true) return;
            var backup = WorkspaceBackup.Read(open.FileName);
            if (MessageBox.Show(owner, $"Mevcut düzen ve notlar yedekteki {backup.Layout.Panels.Count} grup ve {backup.Notebook.Notes.Count} notla değiştirilecek.\nYalnızca güvendiğiniz yedekleri açın. Devam edilsin mi?",
                "Yedeği geri yükle", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            backup.RestoreLinks(shortcuts);
            if (!NotesAvailable && File.Exists(_noteStore.FilePath))
                File.Copy(_noteStore.FilePath, _noteStore.FilePath + ".invalid-" + Guid.NewGuid().ToString("N"));
            _store.Save(backup.Layout);
            try { _noteStore.Save(backup.Notebook); }
            catch { _store.Save(Workspace); throw; }
            Workspace = backup.Layout; _book = backup.Notebook; NotesAvailable = true;
            RebuildPanels(); RefreshNotes(DateTimeOffset.Now); WorkspaceChanged?.Invoke();
            MessageBox.Show(owner, "Düzen ve notlar geri yüklendi.", "WinDesk");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException)
        { ShowError(restore ? "Yedek geri yüklenemedi" : "Yedek oluşturulamadı", ex); }
    }
}
