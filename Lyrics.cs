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
        static readonly Regex stamp = new Regex(@"\[(\d{1,3}):([0-5]?\d)(?:[\.:](\d{1,3}))?\]", RegexOptions.Compiled);
        static readonly Dictionary<string, Sheet> recent = new Dictionary<string, Sheet>();

        public static void ClearRecent()
        {
            lock (recent)
                recent.Clear();
        }

        public static Sheet Parse(string raw, string label)
        {
            Sheet sheet = new Sheet
            {
                Source = label
            };
            var offset = Regex.Match(raw, @"(?i)\[offset:\s*([+-]?\d{1,7})\s*\]");
            double shift = offset.Success ? double.Parse(offset.Groups[1].Value, CultureInfo.InvariantCulture) / 1000 : 0;
            foreach (var line in raw.Split('\n'))
            {
                var times = stamp.Matches(line);
                if (times.Count == 0 || times.Count > 100)
                    continue;
                var text = Regex.Replace(stamp.Replace(line, ""), @"<\d+:\d+(?:\.\d+)?>", "").Trim();
                if (text.Length == 0 || text.Length > 500)
                    continue;
                foreach (Match match in times)
                {
                    double t = int.Parse(match.Groups[1].Value) * 60 + int.Parse(match.Groups[2].Value) + int.Parse(match.Groups[3].Value.PadRight(3, '0')) / 1000.0;
                    sheet.Cues.Add(new Cue { Time = Math.Max(0, t - shift), Text = text });
                }

                if (sheet.Cues.Count > 5000)
                    break;
            }

            sheet.Cues = sheet.Cues.OrderBy(c => c.Time).GroupBy(c => c.Time).Select(g => g.First()).ToList();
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

        public static Sheet ReadFile(string file)
        {
            if (new FileInfo(file).Length > 1024 * 1024)
                throw new InvalidDataException();
            string data;
            try
            {
                data = File.ReadAllText(file, new UTF8Encoding(false, true));
            }
            catch (DecoderFallbackException)
            {
                data = File.ReadAllText(file, Encoding.GetEncoding(936));
            }

            return Parse(data, "本地 LRC");
        }

        static Sheet Local(Snapshot s)
        {
            string music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            var dirs = new List<string>
            {
                Folder
            };
            if (!String.IsNullOrEmpty(music) && Path.IsPathRooted(music) && !music.StartsWith(@"\\"))
                dirs.AddRange(new[] { music, Path.Combine(music, "Lyrics"), Path.Combine(music, "CloudMusic"), Path.Combine(music, "CloudMusic", "Lyric") });
            var names = new[]
            {
                Path.GetFileName(LocalName(s)),
                Safe(s.Artist + " - " + s.Title) + ".lrc",
                Safe(s.Title + " - " + s.Artist) + ".lrc",
                Safe(s.Title) + ".lrc"
            };
            foreach (string dir in dirs)
            {
                if (String.IsNullOrEmpty(dir) || dir.StartsWith(@"\\") || !Directory.Exists(dir))
                    continue;
                foreach (var leaf in names)
                {
                    var file = Path.Combine(dir, leaf);
                    if (!File.Exists(file))
                        continue;
                    try
                    {
                        var f = ReadFile(file);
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
            req.UserAgent = "LilithMusicBar/1.2";
            req.UseDefaultCredentials = false;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (token.Register(req.Abort))
            using (var response = (HttpWebResponse)req.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new IOException();
                using (var stream = response.GetResponseStream())
                using (var buf = new MemoryStream())
                {
                    byte[] chunk = new byte[8192];
                    int count;
                    while ((count = stream.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        if (buf.Length + count > 2 * 1024 * 1024)
                            throw new InvalidDataException();
                        buf.Write(chunk, 0, count);
                    }

                    return (Map)new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(buf.ToArray()));
                }
            }
        }

        static Map MatchSong(Snapshot s, string q, CancellationToken token)
        {
            Map result = Get(Json("api/search/get/web?type=1&offset=0&limit=8&s=" + Uri.EscapeDataString(q), token), "result") as Map;
            var list = Get(result, "songs") as IEnumerable;
            if (list == null)
                return null;
            Map best = null;
            int rank = 0;
            foreach (object entry in list)
            {
                var song = entry as Map;
                if (Norm(Str(song, "name")) != Norm(s.Title))
                    continue;
                var artists = Get(song, "artists") as IEnumerable;
                string target = Norm(s.Artist);
                bool ok = target.Length == 0;
                var found = new List<string>();
                if (artists != null)
                    foreach (object artist in artists)
                    {
                        string name = Norm(Str(artist as Map, "name"));
                        if (name.Length == 0)
                            continue;
                        found.Add(name);
                        if (target == name || (name.Length >= 2 && target.Contains(name)))
                            ok = true;
                    }

                if (!ok)
                    continue;
                int score = 1 + (Norm(Str(Get(song, "album") as Map, "name")) == Norm(s.Album) && s.Album.Length > 0 ? 2 : 0) + (String.Concat(found) == target ? 3 : 0);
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
            if (!s.Active)
                return new Sheet
                {
                    Source = "等待网易云音乐"
                };
            var local = Local(s);
            if (local != null)
                return local;
            if (!online)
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
            catch
            {
                return new Sheet
                {
                    Source = "歌词暂不可用 · 点击重试"
                };
            }
        }
    }
}
