using NotchBot.Core.Modules;

namespace NotchBot.Tests;

public sealed class ClipboardAndShelfTests
{
    [Fact]
    public void ClipboardRingBuffer_SkipsExcludedPasswordFormatsAndEnforcesBounds()
    {
        var buf = new ClipboardRingBuffer(maxItems: 25, maxImages: 5);

        // Review Focus #3: Password manager excluded format must be ignored
        Assert.False(buf.TryPushText("super-secret-password", isExcludedFormat: true));
        Assert.Empty(buf.Entries);

        for (int i = 0; i < 30; i++)
        {
            Assert.True(buf.TryPushText($"clip-{i}", isExcludedFormat: false));
        }
        Assert.Equal(25, buf.Entries.Count);
        Assert.Equal("clip-29", buf.Entries[0].Text);

        // Cap image thumbnails to 5
        for (int i = 0; i < 8; i++)
        {
            Assert.True(buf.TryPushImage(new byte[] { 1, 2, 3, (byte)i }, isExcludedFormat: false));
        }
        Assert.Equal(5, buf.Entries.Count(e => e.Kind == ClipboardEntryKind.Image));
    }

    [Fact]
    public void FileShelfStore_DoesNotDuplicateUserFilesAndPurgesOnlyTempImages()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"notchbot-shelf-{Guid.NewGuid()}");
        var userFile = Path.Combine(Path.GetTempPath(), $"notchbot-user-{Guid.NewGuid()}.txt");
        File.WriteAllText(userFile, "hello");

        try
        {
            var store = new FileShelfStore();
            var u1 = store.AddFile(userFile);
            var u2 = store.AddFile(userFile);
            Assert.NotNull(u1);
            Assert.Equal(u1!.Id, u2!.Id);
            Assert.False(u1.IsTempFile);

            var img = store.AddTempImage(new byte[] { 137, 80, 78, 71 }, tempDir);
            Assert.True(img.IsTempFile);
            Assert.True(File.Exists(img.FilePath));

            store.ClearAndPurgeTempFiles();
            Assert.Empty(store.Items);
            Assert.False(File.Exists(img.FilePath));
            Assert.True(File.Exists(userFile)); // Never delete user's original file!
        }
        finally
        {
            if (File.Exists(userFile)) File.Delete(userFile);
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
