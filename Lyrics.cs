using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Threading;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace LilithMusic
{
    sealed class Cue
    {
        public double Time;
        public string Text;
    }

    sealed class Sheet
    {
        public string Source = "暂无时间轴歌词";
        public double Length;
        public List<Cue> Cues = new List<Cue>();

        public int Index(double current)
        {
            int a = 0, b = Cues.Count;
            while (a < b)
            {
                int m = (a + b) / 2;
                if (Cues[m].Time <= current)
                    a = m + 1;
                else
                    b = m;
            }

            return a - 1;
        }
    }

    static class Words
    {
        public static readonly string Folder = Path.Combine(Program.Root, "Lyrics");
        const int MaxFileBytes = 1024 * 1024, MaxResponseBytes = 2 * MaxFileBytes;
        const int MaxCues = 2000, MaxText = 500, MaxVariants = 8;
        static readonly Regex stamp = new Regex(@"\[([0-9]{1,3}):([0-5]?[0-9])(?:[.:]([0-9]{1,3}))?\]", RegexOptions.Compiled);
        static readonly Regex inline = new Regex(@"<[0-9]+:[0-9]+(?:\.[0-9]+)?>|[\p{Cc}\u2028\u2029]", RegexOptions.Compiled);
        static readonly Dictionary<string, Sheet> recent = new Dictionary<string, Sheet>();

        public static void ClearRecent()
        {
            lock (recent)
                recent.Clear();
        }

        public static Sheet Parse(string raw, string label)
        {
            if (raw == null || raw.Length > MaxFileBytes) throw new InvalidDataException();
            var sheet = new Sheet { Source = label };
            var offset = Regex.Match(raw, @"(?i)\[offset:[ \t]*([+-]?[0-9]{1,7})[ \t]*\]");
            int shift = offset.Success ? int.Parse(offset.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            var groups = new SortedDictionary<int, List<string>>();
            // Validate the source line before expanding a repeated chorus. Bound
            // work even when most timestamps repeat or the lines are malformed.
            var times = new int[100];
            int remaining = 20000;
            using (var reader = new StringReader(raw))
            {
                string line;
                while (remaining > 0 && (line = reader.ReadLine()) != null)
                {
                    if (line.Length > 8192 || line.Length < 6) continue;
                    int count = 0;
                    var match = stamp.Match(line);
                    for (; match.Success && count < times.Length; match = match.NextMatch())
                    {
                        int ms = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 60000
                               + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * 1000
                               + int.Parse(match.Groups[3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture);
                        times[count++] = Math.Max(0, ms - shift);
                    }
                    remaining -= Math.Max(1, count);
                    if (count == 0 || match.Success) continue;
                    var text = inline.Replace(stamp.Replace(line, "").Replace('\t', ' '), "").Trim();
                    if (text.Length == 0 || text.Length > MaxText) continue;
                    for (int i = 0; i < count; i++)
                    {
                        List<string> variants;
                        if (!groups.TryGetValue(times[i], out variants))
                        {
                            if (groups.Count == MaxCues) continue;
                            groups.Add(times[i], new List<string> { text });
                        }
                        // Keep original, translation and pronunciation in source order.
                        else if (variants.Count < MaxVariants && !variants.Contains(text) &&
                            variants.Sum(v => v.Length + 1) + text.Length <= MaxText)
                            variants.Add(text);
                    }
                }
            }

            foreach (var pair in groups)
                sheet.Cues.Add(new Cue { Time = pair.Key / 1000.0, Text = String.Join("\n", pair.Value) });
            return sheet;
        }

        static string Norm(string s)
        {
            return Regex.Replace((s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormKC), @"[\p{P}\p{Z}\s]+", "");
        }

        static string Key(Snapshot s)
        {
            return s.Artist + "\n" + s.Title;
        }

        public static string LocalName(Snapshot s)
        {
            using (var h = SHA256.Create())
                return Path.Combine(Folder, BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(Key(s)))).Replace("-", "").Substring(0, 24) + ".lrc");
        }

        static string Safe(string s)
        {
            return String.Join("_", (s ?? "").Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        }

        static bool LocalPath(string path)
        {
            return !String.IsNullOrEmpty(path) && Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")
                && path.IndexOf(':', 2) < 0;
        }

        static bool LrcName(string leaf)
        {
            return !String.IsNullOrEmpty(leaf) && leaf.Length <= 255 && leaf.Length > 4
                && leaf.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase)
                && leaf.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
                && !Regex.IsMatch(leaf, @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *\.",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static bool LocalDirectory(string dir)
        {
            if (!LocalPath(dir)) return false;
            var type = new DriveInfo(Path.GetPathRoot(dir)).DriveType;
            if (type != DriveType.Fixed && type != DriveType.Removable &&
                type != DriveType.CDRom && type != DriveType.Ram) return false;
            // Check each ancestor before walking into it, including redirected music folders.
            var current = Path.GetPathRoot(dir);
            foreach (var part in dir.Substring(current.Length).Split(Path.DirectorySeparatorChar))
            {
                if (part.Length == 0) continue;
                current = Path.Combine(current, part);
                var entry = new DirectoryInfo(current);
                if (!entry.Exists || (entry.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            }
            return true;
        }

        public static Sheet ReadFile(string file)
        {
            byte[] bytes;
            return ReadFile(file, out bytes);
        }

        public static Sheet ReadFile(string file, out byte[] bytes)
        {
            if (!LocalPath(file) || !LrcName(Path.GetFileName(file))) throw new InvalidDataException();
            file = Path.GetFullPath(file);
            if (!LocalDirectory(Path.GetDirectoryName(file))) throw new InvalidDataException();
            return ReadLocal(file, out bytes);
        }

        static Sheet ReadLocal(string file, out byte[] bytes)
        {
            if ((File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException();
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                return ReadInput(input, out bytes);
        }

        static Sheet ReadInput(Stream input, out byte[] bytes)
        {
            // Decode and import the same bounded snapshot, even if the picker
            // stays open for a confirmation while the original file changes.
            using (var reader = new BinaryReader(input, Encoding.UTF8, true))
            {
                long length = input.Length;
                if (length < 1 || length > MaxFileBytes) throw new InvalidDataException();
                bytes = reader.ReadBytes((int)length);
                if (bytes.Length != length) throw new EndOfStreamException();
            }
            string data;
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
                    data = reader.ReadToEnd();
            }
            catch (DecoderFallbackException)
            {
                data = Encoding.GetEncoding(936).GetString(bytes);
            }

            return Parse(data, "本地 LRC");
        }

        static Sheet Local(Snapshot s, CancellationToken token)
        {
            string music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            var dirs = new List<string>
            {
                Folder
            };
            if (LocalPath(music))
                dirs.AddRange(new[] { music, Path.Combine(music, "Lyrics"), Path.Combine(music, "CloudMusic"), Path.Combine(music, "CloudMusic", "Lyric") });
            var names = new[]
            {
                Path.GetFileName(LocalName(s)),
                Safe(s.Artist + " - " + s.Title) + ".lrc",
                Safe(s.Title + " - " + s.Artist) + ".lrc",
                Safe(s.Title) + ".lrc"
            }.Distinct(StringComparer.OrdinalIgnoreCase).Where(LrcName).ToArray();
            foreach (string dir in dirs)
            {
                token.ThrowIfCancellationRequested();
                string folder;
                try
                {
                    folder = Path.GetFullPath(dir);
                    if (!LocalDirectory(folder)) continue;
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (var leaf in names)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var file = Path.Combine(folder, leaf);
                        if (!File.Exists(file)) continue;
                        byte[] bytes;
                        var f = ReadLocal(file, out bytes);
                        if (f.Cues.Count > 0)
                            return f;
                    }
                    catch
                    {
                    }
                }
            }

            return null;
        }

        static object Get(Map dict, string key)
        {
            object v;
            return dict != null && dict.TryGetValue(key, out v) ? v : null;
        }

        static string Str(Map d, string key)
        {
            return Convert.ToString(Get(d, key), CultureInfo.InvariantCulture) ?? "";
        }

        // Some media sessions report a file path or URL instead of a song name.
        // Leave those local even if the user opted into title/artist lookup.
        static bool QueryText(string value)
        {
            return value != null && value.Length <= 512 && !value.Any(Char.IsControl)
                && !value.Contains("\\") && !value.Contains("//")
                && !Regex.IsMatch(value, @"(?:[A-Za-z]:/|(?:^|\s)(?:/[^/]+/|file:|data:|www\.)|[^\s@]+@[^\s@]+\.\w+|[?&][\w.-]+=|\.(?:mp3|m4a|flac|wav|ncm|aac|ogg|wma|opus)\s*$)",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        static Map Json(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var req = WebRequest.CreateHttp("https://music.163.com/" + path);
            req.Method = "GET";
            req.AllowAutoRedirect = false;
            req.Timeout = 6500;
            req.ReadWriteTimeout = 6500;
            req.Accept = "application/json";
            req.Referer = "https://music.163.com/";
            req.UserAgent = "LilithMusicBar/" + typeof(Words).Assembly.GetName().Version.ToString(2);
            req.UseDefaultCredentials = false;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (token.Register(req.Abort))
            using (var response = (HttpWebResponse)req.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > MaxResponseBytes)
                    throw new IOException();
                using (var stream = response.GetResponseStream())
                using (var buf = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int count;
                    while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (buf.Length + count > MaxResponseBytes)
                            throw new InvalidDataException();
                        buf.Write(chunk, 0, count);
                    }

                    token.ThrowIfCancellationRequested();
                    var codec = new JavaScriptSerializer { MaxJsonLength = MaxResponseBytes, RecursionLimit = 32 };
                    return codec.DeserializeObject(Encoding.UTF8.GetString(buf.GetBuffer(), 0, (int)buf.Length)) as Map;
                }
            }
        }

        static Map MatchSong(Snapshot s, string q, CancellationToken token)
        {
            Map result = Get(Json("api/search/get/web?type=1&offset=0&limit=8&s=" + Uri.EscapeDataString(q), token), "result") as Map;
            var list = Get(result, "songs") as IList;
            if (list == null)
                return null;
            Map best = null;
            int rank = 0;
            var title = Norm(s.Title);
            var target = Norm(s.Artist);
            var album = Norm(s.Album);
            foreach (var song in list.Cast<object>().Take(8).OfType<Map>())
            {
                token.ThrowIfCancellationRequested();
                if (Norm(Str(song, "name")) != title)
                    continue;
                var artists = Get(song, "artists") as IList;
                bool ok = target.Length == 0;
                var found = new List<string>();
                if (artists != null)
                    foreach (var artist in artists.Cast<object>().Take(64).OfType<Map>())
                    {
                        string name = Norm(Str(artist, "name"));
                        if (name.Length == 0)
                            continue;
                        found.Add(name);
                        if (target == name || (name.Length >= 2 && target.Contains(name)))
                            ok = true;
                    }

                if (!ok)
                    continue;
                int score = 1 + (album.Length > 0 && Norm(Str(Get(song, "album") as Map, "name")) == album ? 2 : 0) + (String.Concat(found) == target ? 3 : 0);
                if (score > rank)
                {
                    rank = score;
                    best = song;
                }
            }

            return best;
        }

        public static Sheet Load(Snapshot s, bool online, bool reload, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!s.Active)
                return new Sheet
                {
                    Source = "等待网易云音乐"
                };
            var local = Local(s, token);
            if (local != null)
                return local;
            token.ThrowIfCancellationRequested();
            if (!online || !QueryText(s.Title) || !QueryText(s.Artist))
                return new Sheet
                {
                    Source = "仅本地 · 未找到 LRC"
                };
            string k = Key(s);
            lock (recent)
                if (!reload && recent.ContainsKey(k))
                    return recent[k];
            try
            {
                var song = MatchSong(s, (s.Title + " " + s.Artist).Trim(), token);
                if (song == null && s.Artist.Length > 0)
                    song = MatchSong(s, s.Title, token);
                long id;
                if (song == null || !long.TryParse(Str(song, "id"), out id) || id < 1)
                    return new Sheet
                    {
                        Source = "未匹配到歌曲 · 可导入 LRC"
                    };
                var lyric = Json("api/song/lyric?id=" + id + "&lv=1&kv=-1&tv=-1", token);
                var result = Parse(Str(Get(lyric, "lrc") as Map, "lyric"), "网易云音乐");
                double d;
                if (double.TryParse(Str(song, "duration"), NumberStyles.Number, CultureInfo.InvariantCulture, out d))
                    result.Length = d / 1000;
                if (result.Cues.Count == 0)
                    result.Source = Str(lyric, "nolyric") == "True" ? "纯音乐" : "暂无时间轴歌词";
                lock (recent)
                {
                    token.ThrowIfCancellationRequested();
                    if (recent.Count >= 16)
                        recent.Clear();
                    recent[k] = result;
                }

                return result;
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                token.ThrowIfCancellationRequested();
                return new Sheet
                {
                    Source = "歌词暂不可用 · 点击重试"
                };
            }
        }

#if QA
        public static void CheckInput()
        {
            const string raw = "[offset:10]\r\n[00:00.50][00:02:02]<00:00.5>原文\r[00:00.500]原文\n"
                + "[00:00.5]Translation\n[00:00.50]Romanization\n[1:2.120]尾句";
            var sheet = Parse(raw, "QA");
            if (sheet.Cues.Count != 3 || sheet.Cues[0].Text != "原文\nTranslation\nRomanization"
                || sheet.Cues[1].Text != "原文" || sheet.Index(.489) != -1 || sheet.Index(.49) != 0
                || sheet.Index(2.01) != 1 || sheet.Index(62.11) != 2)
                throw new InvalidDataException("LRC variants and timing");
            var repeated = String.Concat(Enumerable.Repeat("[00:00]", 100));
            var mixed = repeated + "A\n" + repeated + "[00:01]B\n[00:02]" + new string('C', 501)
                + "\n[00:03]" + new string('D', 9000) + "\n[00:04]E";
            var sparse = Parse(mixed, "QA");
            if (sparse.Cues.Count != 2 || sparse.Cues[0].Text != "A" || sparse.Cues[1].Text != "E")
                throw new InvalidDataException("LRC duplicate or oversized lines");
            var many = new StringBuilder();
            for (int i = 0; i < MaxCues + 1; i++) many.AppendFormat(CultureInfo.InvariantCulture, "[{0}:{1}]A\n", i / 60, i % 60);
            if (Parse(many.ToString(), "QA").Cues.Count != MaxCues)
                throw new InvalidDataException("LRC row budget");
            var versions = String.Join("\n", Enumerable.Range(1, MaxVariants + 1).Select(n => "[00:00]" + n));
            if (Parse(versions, "QA").Cues[0].Text.Split('\n').Length != MaxVariants ||
                Parse("[00:00]" + new string('Z', MaxText) + "\n[00:00]A", "QA").Cues[0].Text.Length != MaxText)
                throw new InvalidDataException("LRC variant budget");
            byte[] bytes;
            foreach (var codec in new[] { Encoding.UTF8, Encoding.GetEncoding(936) })
            {
                var data = codec.GetBytes(raw);
                using (var input = new MemoryStream(data, false))
                    if (ReadInput(input, out bytes).Cues[0].Text != sheet.Cues[0].Text || !data.SequenceEqual(bytes))
                        throw new InvalidDataException("LRC encoding or import snapshot");
            }
            using (var input = new MemoryStream(new byte[MaxFileBytes + 1], false))
            {
                try { ReadInput(input, out bytes); throw new Exception("Oversized LRC accepted"); }
                catch (InvalidDataException) { }
            }
            if (!LrcName("曲目.LRC") || LrcName("CON.lrc") || LrcName("track.txt") || LrcName("sub/track.lrc")
                || LocalPath(@"\\server\files\track.lrc") || LocalPath("track.lrc") || LocalPath(@"C:\file:track.lrc")
                || !QueryText("A/B") || QueryText(@"C:\Music\track.mp3") || QueryText("https://example.invalid/track")
                || QueryText("name@example.invalid") || QueryText("record.NCM") || QueryText("name?key=value")
                || QueryText("file:track") || QueryText("//server/folder") || QueryText("data:text/plain,abc"))
                throw new InvalidDataException("LRC paths or query privacy");
        }
#endif
    }
}
