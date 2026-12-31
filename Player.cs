using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace LilithMusic
{
    sealed class Snapshot
    {
        public string Title = "", Artist = "", Album = "";
        public bool Playing, HasTime, Prev, Next, Toggle;
        public double Position, Duration, Measured;
        public bool CanSeek;
        public string Source = "";
        public double MinSeek, MaxSeek;

        internal bool Allows(double value)
        {
            return Active && CanSeek && HasTime && MinSeek >= 0 && MaxSeek > MinSeek &&
                   MaxSeek <= Duration && Duration <= TimeSpan.MaxValue.TotalSeconds - 1 &&
                   value >= MinSeek && value <= MaxSeek;
        }

        internal bool CanCommit(Snapshot current, double value)
        {
            return Allows(value) && current != null && current.Allows(value) &&
                   Key == current.Key && Source == current.Source && Math.Abs(Duration - current.Duration) < .2;
        }
        public BitmapSource Cover;
        public string Key
        {
            get
            {
                return Title + "\n" + Artist + "\n" + Album;
            }
        }

        public bool Active
        {
            get
            {
                return !String.IsNullOrWhiteSpace(Title);
            }
        }
    }

    sealed class Player
    {
        Manager manager;
        string artKey = "";
        BitmapSource art;
        static readonly Stopwatch watch = Stopwatch.StartNew();
        public static double Now
        {
            get
            {
                return watch.Elapsed.TotalSeconds;
            }
        }

        static async Task<T> Finish<T>(IAsyncOperation<T> operation)
        {
            var info = (IAsyncInfo)operation;
            var until = Now + 4;
            try
            {
                while (info.Status == AsyncStatus.Started)
                {
                    if (Now > until)
                    {
                        info.Cancel();
                        throw new TimeoutException();
                    }

                    await Task.Delay(16).ConfigureAwait(false);
                }

                return operation.GetResults();
            }
            finally
            {
                try
                {
                    info.Close();
                }
                catch
                {
                }
            }
        }

        static bool IsCloud(string id)
        {
            return string.Equals(id, "cloudmusic.exe", StringComparison.OrdinalIgnoreCase) || (!String.IsNullOrEmpty(id) && id.IndexOf("netease", StringComparison.OrdinalIgnoreCase) >= 0 && id.IndexOf("cloudmusic", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        async Task<Session> Find()
        {
            if (manager == null)
                manager = await Finish(Manager.RequestAsync()).ConfigureAwait(false);
            var candidates = manager.GetSessions().Where(s => IsCloud(s.SourceAppUserModelId)).ToList();
            return candidates.FirstOrDefault(s => s.GetPlaybackInfo().PlaybackStatus == Status.Playing) ?? candidates.FirstOrDefault();
        }

        static bool CoverDimensions(int width, int height)
        {
            return width > 0 && height > 0 && width <= 16384 && height <= 16384 &&
                (long)width * height <= 40000000;
        }

        static BitmapSource DecodeCover(byte[] bytes)
        {
            using (var ms = new MemoryStream(bytes, false))
            {
                var header = BitmapFrame.Create(ms, BitmapCreateOptions.DelayCreation |
                    BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                int width = header.PixelWidth, height = header.PixelHeight;
                if (!CoverDimensions(width, height)) return null;
                ms.Position = 0;
                var cover = new BitmapImage();
                cover.BeginInit();
                cover.StreamSource = ms;
                cover.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                cover.CacheOption = BitmapCacheOption.OnLoad;
                if (width >= height) cover.DecodePixelWidth = Math.Min(192, width);
                else cover.DecodePixelHeight = Math.Min(192, height);
                cover.EndInit();
                cover.Freeze();
                return cover;
            }
        }

#if QA
        internal static void CheckCover()
        {
            if (CoverDimensions(0, 50) || CoverDimensions(30000, 1) || CoverDimensions(7000, 7000))
                throw new Exception("Cover dimensions");
            foreach (int width in new[] { 8, 320, 640 })
            {
                const int height = 350;
                var image = BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Gray8,
                    null, new byte[width * height], width);
                using (var ms = new MemoryStream())
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    encoder.Save(ms);
                    var decoded = DecodeCover(ms.ToArray());
                    if (!decoded.IsFrozen || Math.Max(decoded.PixelWidth, decoded.PixelHeight) != 192)
                        throw new Exception("Oversized thumbnail");
                }
            }
        }
#endif

        static async Task<BitmapSource> Cover(IRandomAccessStreamReference image)
        {
            if (image == null)
                return null;
            using (var s = await Finish(image.OpenReadAsync()).ConfigureAwait(false))
            {
                ulong length = s.Size;
                if (length == 0 || length > 8 * 1024 * 1024)
                    return null;
                using (var reader = new DataReader(s))
                {
                    uint size = (uint)length;
                    uint n = await Finish<uint>((IAsyncOperation<uint>)reader.LoadAsync(size)).ConfigureAwait(false);
                    if (n != size) return null;
                    var bytes = new byte[n];
                    reader.ReadBytes(bytes);
                    return DecodeCover(bytes);
                }
            }
        }

        public async Task<Snapshot> Read()
        {
            try
            {
                var s = await Find().ConfigureAwait(false);
                if (s == null)
                {
                    art = null;
                    artKey = "";
                    return new Snapshot();
                }

                var p = await Finish(s.TryGetMediaPropertiesAsync()).ConfigureAwait(false);
                var state = s.GetPlaybackInfo();
                var c = state.Controls;
                var view = new Snapshot
                {
                    Source = s.SourceAppUserModelId,
                    Title = (p.Title ?? "").Trim(),
                    Artist = (p.Artist ?? "").Trim(),
                    Album = (p.AlbumTitle ?? "").Trim(),
                    Playing = state.PlaybackStatus == Status.Playing,
                    Prev = c.IsPreviousEnabled,
                    Next = c.IsNextEnabled,
                    Toggle = c.IsPlayPauseToggleEnabled || (state.PlaybackStatus == Status.Playing ? c.IsPauseEnabled : c.IsPlayEnabled),
                    Measured = Now
                };
                try
                {
                    var t = s.GetTimelineProperties();
                    view.Duration = t.EndTime.TotalSeconds;
                    view.Position = Math.Max(0, t.Position.TotalSeconds);
                    view.HasTime = view.Duration > 0 && t.LastUpdatedTime.Year >= 2000 && view.Position <= view.Duration + 2;
                    view.MinSeek = Math.Max(0, t.MinSeekTime.TotalSeconds);
                    view.MaxSeek = Math.Min(view.Duration, t.MaxSeekTime.TotalSeconds);
                    view.CanSeek = view.HasTime && c.IsPlaybackPositionEnabled && view.MaxSeek > view.MinSeek;
                    if (view.HasTime && view.Playing)
                    {
                        double elapsed = (DateTimeOffset.UtcNow - t.LastUpdatedTime).TotalSeconds;
                        if (elapsed > 0 && elapsed < view.Duration)
                            view.Position = Math.Min(view.Duration, view.Position + elapsed);
                    }
                }
                catch
                {
                }

                if (artKey != view.Key || (art == null && p.Thumbnail != null))
                {
                    artKey = view.Key;
                    art = null;
                    try
                    {
                        art = await Cover(p.Thumbnail).ConfigureAwait(false);
                    }
                    catch
                    {
                    }
                }

                view.Cover = art;
                return view;
            }
            catch
            {
                manager = null;
                throw;
            }
        }

        // Never issue a delayed drag to a replacement track or another player.
        public async Task<bool> Seek(Snapshot expected, double seconds)
        {
            if (!expected.Allows(seconds)) return false;
            var s = await Find().ConfigureAwait(false);
            if (s == null || s.SourceAppUserModelId != expected.Source) return false;
            var p = await Finish(s.TryGetMediaPropertiesAsync()).ConfigureAwait(false);
            var t = s.GetTimelineProperties();
            var current = new Snapshot
            {
                Source = s.SourceAppUserModelId,
                Title = (p.Title ?? "").Trim(), Artist = (p.Artist ?? "").Trim(), Album = (p.AlbumTitle ?? "").Trim(),
                HasTime = t.LastUpdatedTime.Year >= 2000, Duration = t.EndTime.TotalSeconds,
                MinSeek = Math.Max(0, t.MinSeekTime.TotalSeconds),
                MaxSeek = Math.Min(t.EndTime.TotalSeconds, t.MaxSeekTime.TotalSeconds),
                CanSeek = s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled
            };
            if (!expected.CanCommit(current, seconds)) return false;
            return await Finish(s.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks)).ConfigureAwait(false);
        }

        public async Task<bool> Control(int action)
        {
            var s = await Find().ConfigureAwait(false);
            if (s == null)
                return false;
            var info = s.GetPlaybackInfo();
            var c = info.Controls;
            if (action < 0)
                return c.IsPreviousEnabled && await Finish(s.TrySkipPreviousAsync()).ConfigureAwait(false);
            if (action > 0)
                return c.IsNextEnabled && await Finish(s.TrySkipNextAsync()).ConfigureAwait(false);
            if (c.IsPlayPauseToggleEnabled)
                return await Finish(s.TryTogglePlayPauseAsync()).ConfigureAwait(false);
            if (info.PlaybackStatus == Status.Playing)
                return c.IsPauseEnabled && await Finish(s.TryPauseAsync()).ConfigureAwait(false);
            return c.IsPlayEnabled && await Finish(s.TryPlayAsync()).ConfigureAwait(false);
        }
    }

    sealed class PositionClock
    {
        public double Base, Epoch, Offset;
        public bool Running;
        public double Playback { get { return Math.Max(0, Base + (Running ? Player.Now - Epoch : 0)); } }
        public double Seconds
        {
            get
            {
                return Math.Max(0, Base + (Running ? Player.Now - Epoch : 0) + Offset);
            }
        }

        public void Update(Snapshot s, bool changed)
        {
            double stamp = Player.Now;
            double value = Base + (Running ? stamp - Epoch : 0);
            if (changed)
            {
                value = 0;
                Offset = 0;
            }

            if (s.HasTime)
                value = s.Position + (s.Playing ? Math.Max(0, stamp - s.Measured) : 0);
            Base = value;
            Epoch = stamp;
            Running = s.Playing;
        }

        public void Align(double seconds)
        {
            Offset = seconds - Base - (Running ? Player.Now - Epoch : 0);
        }
    }
}
