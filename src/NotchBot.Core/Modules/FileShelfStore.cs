namespace NotchBot.Core.Modules;

public sealed record ShelfItem(
    Guid Id,
    string FilePath,
    string DisplayName,
    string Extension,
    long SizeBytes,
    bool IsTempFile);

public sealed class FileShelfStore
{
    private readonly List<ShelfItem> _items = new();
    private readonly object _lock = new();

    public IReadOnlyList<ShelfItem> Items
    {
        get
        {
            lock (_lock) return _items.ToList();
        }
    }

    public ShelfItem? AddFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var full = Path.GetFullPath(path);
        if (!File.Exists(full) && !Directory.Exists(full)) return null;

        lock (_lock)
        {
            var existing = _items.FirstOrDefault(i => i.FilePath.Equals(full, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;

            long size = File.Exists(full) ? new FileInfo(full).Length : 0;
            var ext = Directory.Exists(full) ? "DIR" : Path.GetExtension(full).TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrEmpty(ext)) ext = "FILE";

            var item = new ShelfItem(Guid.NewGuid(), full, Path.GetFileName(full), ext, size, IsTempFile: false);
            _items.Insert(0, item);
            return item;
        }
    }

    public ShelfItem AddTempImage(byte[] pngBytes, string tempDir)
    {
        Directory.CreateDirectory(tempDir);
        var fileName = $"clip-{DateTime.UtcNow:HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.png";
        var full = Path.Combine(tempDir, fileName);
        File.WriteAllBytes(full, pngBytes);

        var item = new ShelfItem(Guid.NewGuid(), full, fileName, "PNG", pngBytes.Length, IsTempFile: true);
        lock (_lock)
        {
            _items.Insert(0, item);
        }
        return item;
    }

    public void Remove(Guid id)
    {
        ShelfItem? removed = null;
        lock (_lock)
        {
            var idx = _items.FindIndex(i => i.Id == id);
            if (idx >= 0)
            {
                removed = _items[idx];
                _items.RemoveAt(idx);
            }
        }

        if (removed is { IsTempFile: true } && File.Exists(removed.FilePath))
        {
            try { File.Delete(removed.FilePath); } catch { }
        }
    }

    public void ClearAndPurgeTempFiles()
    {
        List<ShelfItem> snapshot;
        lock (_lock)
        {
            snapshot = _items.ToList();
            _items.Clear();
        }

        foreach (var item in snapshot)
        {
            if (item.IsTempFile && File.Exists(item.FilePath))
            {
                try { File.Delete(item.FilePath); } catch { }
            }
        }
    }
}
