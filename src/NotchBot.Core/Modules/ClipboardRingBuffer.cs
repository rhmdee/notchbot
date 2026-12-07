namespace NotchBot.Core.Modules;

public enum ClipboardEntryKind
{
    Text,
    Image
}

public sealed record ClipboardEntry(
    Guid Id,
    ClipboardEntryKind Kind,
    string? Text,
    byte[]? ImagePngBytes,
    DateTimeOffset CapturedAt);

/// <summary>
/// Strictly RAM-only bounded clipboard history. Never persists to disk and skips password-manager excluded entries.
/// </summary>
public sealed class ClipboardRingBuffer
{
    private readonly int _maxItems;
    private readonly int _maxImages;
    private readonly List<ClipboardEntry> _entries = new();
    private readonly object _lock = new();

    public ClipboardRingBuffer(int maxItems = 25, int maxImages = 5)
    {
        _maxItems = Math.Max(1, maxItems);
        _maxImages = Math.Max(1, maxImages);
    }

    public IReadOnlyList<ClipboardEntry> Entries
    {
        get
        {
            lock (_lock) return _entries.ToList();
        }
    }

    public bool TryPushText(string? text, bool isExcludedFormat)
    {
        if (isExcludedFormat || string.IsNullOrWhiteSpace(text))
            return false;

        lock (_lock)
        {
            // Deduplicate if identical to existing entry
            _entries.RemoveAll(e => e.Kind == ClipboardEntryKind.Text && e.Text == text);
            _entries.Insert(0, new ClipboardEntry(Guid.NewGuid(), ClipboardEntryKind.Text, text, null, DateTimeOffset.UtcNow));
            EnforceLimits();
        }
        return true;
    }

    public bool TryPushImage(byte[]? pngBytes, bool isExcludedFormat)
    {
        if (isExcludedFormat || pngBytes is null || pngBytes.Length == 0)
            return false;

        lock (_lock)
        {
            _entries.Insert(0, new ClipboardEntry(Guid.NewGuid(), ClipboardEntryKind.Image, null, pngBytes, DateTimeOffset.UtcNow));
            EnforceLimits();
        }
        return true;
    }

    public void Clear()
    {
        lock (_lock) _entries.Clear();
    }

    private void EnforceLimits()
    {
        int imgCount = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Kind == ClipboardEntryKind.Image)
            {
                imgCount++;
                if (imgCount > _maxImages)
                {
                    _entries.RemoveAt(i);
                    i--;
                }
            }
        }

        while (_entries.Count > _maxItems)
        {
            _entries.RemoveAt(_entries.Count - 1);
        }
    }
}
