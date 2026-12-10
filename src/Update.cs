using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WtKillSounds
{
    internal sealed class UpdateInfo
    {
        public string Version = string.Empty;
        public string Url = string.Empty;
        public string Sha256 = string.Empty;
        public string Notes = string.Empty;
        public long Size;
    }

    internal static class UpdateConfig
    {
        /// <summary>
        /// Address of update.json on the release host. A non-empty
        /// updateFeedUrl in settings.json wins over this value, which is handy
        /// for testing and for pointing at a mirror without rebuilding.
        /// </summary>
        public const string FeedUrl = "https://github.com/Lzyprojection/wt-kill-sounds/releases/latest/download/update.json";

        public const string UserAgent = "WtKillSounds-updater/1.0";
    }

    /// <summary>
    /// Checks a static update.json, downloads the release zip and stages the
    /// self-replacement through a copy of this executable.
    /// </summary>
    internal static class UpdateChecker
    {
        public static string CurrentVersion
        {
            get
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                return version.Major.ToString(CultureInfo.InvariantCulture) + "." +
                       version.Minor.ToString(CultureInfo.InvariantCulture) + "." +
                       version.Build.ToString(CultureInfo.InvariantCulture);
            }
        }

        public static string FeedUrl(AppSettings settings)
        {
            if (settings != null && settings.UpdateFeedUrl != null && settings.UpdateFeedUrl.Trim().Length > 0)
                return settings.UpdateFeedUrl.Trim();
            return UpdateConfig.FeedUrl;
        }

        /// <summary>Returns the newer release, or null when this build is current.</summary>
        public static UpdateInfo Check(string feedUrl)
        {
            if (string.IsNullOrEmpty(feedUrl)) throw new InvalidOperationException("没有配置更新源");

            string json = GetText(feedUrl, 15000);
            if (json.TrimStart().StartsWith("<", StringComparison.Ordinal))
                throw new InvalidDataException("更新源返回的是网页而不是 update.json：请确认 Release 里上传了名为 update.json 的附件");

            Dictionary<string, object> map =
                new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (map == null) throw new InvalidDataException("update.json 格式不正确");

            UpdateInfo info = new UpdateInfo();
            info.Version = ReadString(map, "version").Trim();
            info.Url = ReadString(map, "url").Trim();
            info.Sha256 = ReadString(map, "sha256").Trim();
            info.Notes = ReadString(map, "notes").Trim();
            info.Size = ReadLong(map, "size");

            if (info.Version.Length == 0) throw new InvalidDataException("update.json 缺少 version");
            if (info.Url.Length == 0) throw new InvalidDataException("update.json 缺少 url");
            if (info.Url.IndexOf("://", StringComparison.Ordinal) < 0)
            {
                info.Url = new Uri(new Uri(feedUrl), info.Url).ToString();
            }

            return IsNewer(info.Version, CurrentVersion) ? info : null;
        }

        public static bool IsNewer(string remote, string local)
        {
            int[] newer = ParseVersion(remote);
            int[] current = ParseVersion(local);
            int length = Math.Max(newer.Length, current.Length);
            for (int i = 0; i < length; i++)
            {
                int a = i < newer.Length ? newer[i] : 0;
                int b = i < current.Length ? current[i] : 0;
                if (a > b) return true;
                if (a < b) return false;
            }
            return false;
        }

        private static int[] ParseVersion(string value)
        {
            string text = (value ?? string.Empty).Trim();
            if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text.Substring(1);
            string[] parts = text.Split('.');
            List<int> numbers = new List<int>();
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                int cut = 0;
                while (cut < part.Length && part[cut] >= '0' && part[cut] <= '9') cut++;
                if (cut == 0) break;
                int number;
                if (!int.TryParse(part.Substring(0, cut), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) break;
                numbers.Add(number);
            }
            return numbers.ToArray();
        }

        /// <summary>
        /// Downloads the release, verifies it and returns the path of the new
        /// executable. Returns null and fills <paramref name="error"/> on failure.
        /// </summary>
        public static string Prepare(UpdateInfo info, out string error)
        {
            error = null;
            try
            {
                string directory = UpdateDirectory;
                Directory.CreateDirectory(directory);
                string download = Path.Combine(directory, "download.bin");
                Download(info.Url, download);
                if (info.Size > 0 && new FileInfo(download).Length != info.Size)
                    throw new InvalidDataException("下载的文件大小不符");
                if (info.Sha256.Length > 0)
                {
                    string actual = Hash(download);
                    if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("sha256 校验失败");
                }

                string target = Path.Combine(directory, "WtKillSounds-new.exe");
                if (File.Exists(target)) File.Delete(target);
                if (LooksLikeZip(download)) ExtractExecutable(download, target);
                else File.Copy(download, target, true);
                return target;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Write("update prepare failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Copies this executable next to the staged file and starts it in
        /// apply mode; it waits for this process to exit, swaps the files and
        /// relaunches the application.
        /// </summary>
        public static void StartUpdater(string newExecutable)
        {
            string directory = UpdateDirectory;
            string updater = Path.Combine(directory, "WtKillSounds-updater-" +
                DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture) + ".exe");
            string current = Process.GetCurrentProcess().MainModule.FileName;
            File.Copy(current, updater, true);

            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = updater;
            start.Arguments = "--apply-update " + Quote(newExecutable) + " " + Quote(current) + " " +
                              Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
            start.WorkingDirectory = directory;
            Process.Start(start);
        }

        public static string UpdateDirectory
        {
            get { return Path.Combine(Path.GetTempPath(), "WtKillSounds-update"); }
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty) + "\"";
        }

        private static bool LooksLikeZip(string path)
        {
            try
            {
                using (FileStream stream = File.OpenRead(path))
                {
                    return stream.ReadByte() == 'P' && stream.ReadByte() == 'K';
                }
            }
            catch { return false; }
        }

        private static void ExtractExecutable(string archivePath, string target)
        {
            using (ZipArchive archive = ZipFile.OpenRead(archivePath))
            {
                ZipArchiveEntry found = null;
                for (int i = 0; i < archive.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = archive.Entries[i];
                    string name = entry.FullName ?? string.Empty;
                    if (name.EndsWith("WtKillSounds.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        found = entry;
                        break;
                    }
                }
                if (found == null) throw new InvalidDataException("更新包里没有 WtKillSounds.exe");
                found.ExtractToFile(target, true);
            }
        }

        private static string GetText(string url, int timeout)
        {
            return Execute(url, timeout, delegate(HttpWebRequest request)
            {
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            });
        }

        private static void Download(string url, string path)
        {
            Execute(url, 60000, delegate(HttpWebRequest request)
            {
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (Stream input = response.GetResponseStream())
                using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[81920];
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, read);
                }
                return true;
            });
        }

        private static IWebProxy _lastGoodProxy;
        private static bool _hasGoodProxy;

        /// <summary>
        /// Runs a request through the system proxy, falling back to the common
        /// local proxy ports when the Windows proxy switch is off. Clash and
        /// similar tools often keep running while the system proxy is toggled
        /// off, which would otherwise make GitHub unreachable.
        /// </summary>
        private static T Execute<T>(string url, int timeout, Func<HttpWebRequest, T> action)
        {
            List<IWebProxy> candidates = ProxyCandidates(url);
            if (_hasGoodProxy)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (SameProxy(candidates[i], _lastGoodProxy))
                    {
                        IWebProxy known = candidates[i];
                        candidates.RemoveAt(i);
                        candidates.Insert(0, known);
                        break;
                    }
                }
            }

            Exception last = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                int attemptTimeout = i == 0 ? timeout : Math.Min(timeout, 8000);
                try
                {
                    HttpWebRequest request = CreateRequest(url, attemptTimeout, candidates[i]);
                    T result = action(request);
                    _lastGoodProxy = candidates[i];
                    _hasGoodProxy = true;
                    return result;
                }
                catch (WebException ex)
                {
                    // A 404/500 is a real answer; only retry transport failures.
                    if (ex.Status == WebExceptionStatus.ProtocolError) throw;
                    last = ex;
                }
                catch (IOException ex)
                {
                    last = ex;
                }
            }
            throw last ?? new InvalidOperationException("更新请求失败");
        }

        private static List<IWebProxy> ProxyCandidates(string url)
        {
            List<IWebProxy> list = new List<IWebProxy>();
            Uri target;
            if (!Uri.TryCreate(url, UriKind.Absolute, out target)) return list;
            if (target.IsLoopback)
            {
                list.Add(null); // never proxy 127.0.0.1 (the game API / tests)
                return list;
            }

            IWebProxy system = WebRequest.DefaultWebProxy;
            bool systemIsProxy = false;
            try
            {
                if (system != null)
                {
                    Uri resolved = system.GetProxy(target);
                    systemIsProxy = resolved != null && !resolved.Equals(target);
                }
            }
            catch { }

            if (systemIsProxy)
            {
                list.Add(system);
                AddLocalProxy(list, target, 7897);
                AddLocalProxy(list, target, 7890);
            }
            else
            {
                // Windows proxy is off: try the usual local ports first and
                // fall back to a direct connection last.
                AddLocalProxy(list, target, 7897);
                AddLocalProxy(list, target, 7890);
                list.Add(null);
            }
            return list;
        }

        private static void AddLocalProxy(List<IWebProxy> list, Uri target, int port)
        {
            WebProxy proxy = new WebProxy("http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture));
            proxy.BypassProxyOnLocal = true;
            for (int i = 0; i < list.Count; i++)
            {
                if (SameProxy(list[i], proxy)) return;
            }
            list.Add(proxy);
        }

        private static bool SameProxy(IWebProxy left, IWebProxy right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null) return false;
            try
            {
                Uri probe = new Uri("https://example.com/");
                Uri a = left.GetProxy(probe);
                Uri b = right.GetProxy(probe);
                return a != null && b != null && a.Equals(b);
            }
            catch { return false; }
        }

        private static HttpWebRequest CreateRequest(string url, int timeout, IWebProxy proxy)
        {
            if (!Uri.IsWellFormedUriString(url, UriKind.Absolute))
                throw new InvalidOperationException("更新地址无效：" + url);

            // GitHub and most hosts require TLS 1.2; .NET 4.x does not always
            // negotiate it unless asked.
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }
            catch { }

            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Proxy = proxy;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.KeepAlive = false;
            request.AllowAutoRedirect = true;
            request.UserAgent = UpdateConfig.UserAgent;
            return request;
        }

        private static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        private static string ReadString(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return string.Empty;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static long ReadLong(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null) return 0;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }
    }
}
