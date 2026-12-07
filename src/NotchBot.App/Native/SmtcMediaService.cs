using System.IO;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace NotchBot.App.Native;

public sealed record MediaSnapshot(
    bool IsPlaying,
    string Title,
    string Artist,
    string SourceApp,
    BitmapImage? AlbumArt,
    string AccentHex);

public sealed class SmtcMediaService : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;

    public MediaSnapshot Current { get; private set; } = new(false, "Nothing playing", "Ready", "", null, "#A78BFA");
    public event Action<MediaSnapshot>? MediaChanged;

    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => AttachCurrentSession();
            AttachCurrentSession();
        }
        catch
        {
            // SMTC unavailable on some stripped Windows SKUs
        }
    }

    public async Task PlayPauseAsync()
    {
        try { if (_currentSession is not null) await _currentSession.TryTogglePlayPauseAsync(); } catch { }
    }

    public async Task NextAsync()
    {
        try { if (_currentSession is not null) await _currentSession.TrySkipNextAsync(); } catch { }
    }

    public async Task PreviousAsync()
    {
        try { if (_currentSession is not null) await _currentSession.TrySkipPreviousAsync(); } catch { }
    }

    private void AttachCurrentSession()
    {
        if (_currentSession is not null)
        {
            _currentSession.MediaPropertiesChanged -= OnSessionUpdated;
            _currentSession.PlaybackInfoChanged -= OnSessionUpdated;
        }

        _currentSession = _manager?.GetCurrentSession();
        if (_currentSession is not null)
        {
            _currentSession.MediaPropertiesChanged += OnSessionUpdated;
            _currentSession.PlaybackInfoChanged += OnSessionUpdated;
            _ = RefreshAsync();
        }
        else
        {
            Current = new(false, "Nothing playing", "Ready", "", null, "#A78BFA");
            MediaChanged?.Invoke(Current);
        }
    }

    private void OnSessionUpdated(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        var session = _currentSession;
        if (session is null) return;

        try
        {
            var playback = session.GetPlaybackInfo();
            var isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var props = await session.TryGetMediaPropertiesAsync();
            var title = string.IsNullOrWhiteSpace(props.Title) ? "Unknown Track" : props.Title;
            var artist = string.IsNullOrWhiteSpace(props.Artist) ? "Unknown Artist" : props.Artist;
            var app = session.SourceAppUserModelId ?? "";
            if (app.Contains('!')) app = app.Split('!')[0];

            BitmapImage? thumb = null;
            string accentHex = "#A78BFA";

            if (props.Thumbnail is not null)
            {
                using var stream = await props.Thumbnail.OpenReadAsync();
                using var netStream = stream.AsStreamForRead();
                using var ms = new MemoryStream();
                await netStream.CopyToAsync(ms);
                ms.Position = 0;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 64; // Keeps RAM tiny
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                thumb = bmp;
                accentHex = ExtractClampedAccentHex(bmp);
            }

            Current = new MediaSnapshot(isPlaying, title, artist, app, thumb, accentHex);
            MediaChanged?.Invoke(Current);
        }
        catch { }
    }

    private static string ExtractClampedAccentHex(BitmapSource bmp)
    {
        try
        {
            var stride = bmp.PixelWidth * 4;
            var pixels = new byte[stride * bmp.PixelHeight];
            bmp.CopyPixels(pixels, stride, 0);

            long rSum = 0, gSum = 0, bSum = 0, count = 0;
            for (int i = 0; i < pixels.Length - 3; i += 16)
            {
                byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (r + g + b < 60) continue; // skip near-black pixels
                rSum += r; gSum += g; bSum += b; count++;
            }

            if (count == 0) return "#A78BFA";
            double rAvg = rSum / (double)count;
            double gAvg = gSum / (double)count;
            double bAvg = bSum / (double)count;

            // Clamp luminance so it stays crisp and bright on #000000 OLED
            double lum = (0.299 * rAvg + 0.587 * gAvg + 0.114 * bAvg) / 255.0;
            if (lum < 0.60 && lum > 0.01)
            {
                double boost = 0.65 / lum;
                rAvg = Math.Min(255, rAvg * boost);
                gAvg = Math.Min(255, gAvg * boost);
                bAvg = Math.Min(255, bAvg * boost);
            }

            return $"#{(int)rAvg:X2}{(int)gAvg:X2}{(int)bAvg:X2}";
        }
        catch
        {
            return "#A78BFA";
        }
    }

    public void Dispose()
    {
        if (_currentSession is not null)
        {
            _currentSession.MediaPropertiesChanged -= OnSessionUpdated;
            _currentSession.PlaybackInfoChanged -= OnSessionUpdated;
        }
    }
}
