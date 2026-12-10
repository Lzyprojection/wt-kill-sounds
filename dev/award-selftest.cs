using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Media;

namespace WtKillSounds
{
    /// <summary>
    /// Console self-test for the award catalog, the settings dialogs and the
    /// updater. Compiled by hand together with src/*.cs (Program.cs excluded);
    /// see dev/run-selftest.ps1.
    /// </summary>
    internal static class AwardSelfTest
    {
        [STAThread]
        private static void Main()
        {
            string[] samples = new string[]
            {
                "玩家甲（T-34）获得成就 “先拔头筹！”",
                "别人（T-34）获得成就 “双杀！”",
                "玩家甲（T-34）获得成就 “连杀 ×4！”",
                "玩家甲（T-34）获得成就 “全新的嘉奖！”",
                "玩家甲 (T-34) has achieved \"First Strike!\"",
                "Dogbolter (HMS Rodney) has delivered the first strike!",
                "玩家甲（T-34）击毁了 玩家乙（T-34）",
                "玩家甲 获得了成就 “三杀！”",
                "玩家甲（T-34）获得成就 “连杀 ×12！”",
                "some ordinary chat line",
                "=FLXG= Lzyprojection (P-63C) has achieved \"Shadow strike streak: x3!\"",
                "Leo (F-2A) has achieved \"Double strike!\"",
                "=FLXG= Lzyprojection (F-15E) has achieved \"Ground multi strike x6!\"",
                "Florence (T-34-57) has achieved \"Base capturer streak: x2!\"",
                "Ada (TIS MA) has achieved \"Fighter Rescuer\"",
                "Vyacheslav (Chi-Nu) has achieved \"The Best Squad\"",
                "=FLXG= Lzyprojection (M42) has achieved \"Wing Breaker\"",
                "Toshiaki (P-51D) has achieved \"Heavy Metal Fury\"",
                "Ada (TIS MA) has achieved \"On Hand\"",
                "Vyacheslav (Chi-Nu) has achieved \"Balancer\""
            };

            for (int i = 0; i < samples.Length; i++)
            {
                AwardInfo award = AwardCatalog.Classify(samples[i]);
                if (award == null)
                {
                    Console.WriteLine("case" + (i + 1) + "=null");
                }
                else
                {
                    Console.WriteLine("case" + (i + 1) + "=" + award.Id + "|" + award.Count + "|" + award.Who);
                }
            }

            string[] killSamples = new string[]
            {
                "Minori (F-15C) destroyed Howitzer",
                "Minori (F-15C) destroyed BTR-152A",
                "Taras (F-15EX) destroyed weapons/us_aim_120d/short",
                "Adalwulf (F-15EX) destroyed [ai] MiG-15bis ISh",
                "=FLXG= Lzyprojection (F-15EX) shot down Adalwulf (F-15EX)",
                "玩家甲（T-34）击毁了 玩家乙（T-34）",
                "玩家甲（T-34）击毁了 榴弹炮",
                "玩家甲（T-34）击毁了 weapons/aim_9l"
            };
            for (int i = 0; i < killSamples.Length; i++)
            {
                KillInfo kill = KillMonitor.ClassifyKill(killSamples[i]);
                if (kill == null)
                {
                    Console.WriteLine("kill" + (i + 1) + "=null");
                }
                else
                {
                    Console.WriteLine("kill" + (i + 1) + "=" + kill.Kind + "|" + kill.Victim + "|" + kill.Attacker +
                                      "|" + kill.AttackerVehicle + ">" + kill.VictimVehicle + "|air=" + kill.Aircraft);
                }
            }

            try
            {
                AppSettings sample = new AppSettings();
                sample.Normalize();
                sample.Awards["firstStrike"].Enabled = false;
                sample.Awards["multiStrike"].SoundPath = "C:\\sounds\\multi.m4a";
                sample.AwardSoundsEnabled = false;
                sample.MissileKill.Enabled = false;
                sample.MissileKill.SoundPath = "C:\\sounds\\missile.m4a";
                sample.AiGroundKill.SoundPath = "C:\\sounds\\ai.m4a";
                sample.SoundPaths = new System.Collections.Generic.List<string>();
                sample.SoundPaths.Add("C:\\sounds\\a.m4a");
                sample.SoundPaths.Add("C:\\sounds\\b.m4a");
                sample.SoundVolumes["C:\\sounds\\a.m4a"] = 60;
                sample.OverlayEnabled = false;
                sample.OverlayOpacity = 55;
                sample.OverlayScale = 120;
                sample.OverlayCardDx = 90;
                sample.OverlayCardDy = 45;
                sample.OverlayCalloutDy = -30;
                string json = sample.ToJson();
                System.Web.Script.Serialization.JavaScriptSerializer serializer =
                    new System.Web.Script.Serialization.JavaScriptSerializer();
                System.Collections.Generic.Dictionary<string, object> map =
                    serializer.DeserializeObject(json) as System.Collections.Generic.Dictionary<string, object>;
                System.Collections.Generic.Dictionary<string, object> awards =
                    map["awardSounds"] as System.Collections.Generic.Dictionary<string, object>;
                System.Collections.Generic.Dictionary<string, object> multi =
                    awards["multiStrike"] as System.Collections.Generic.Dictionary<string, object>;
                System.Collections.Generic.Dictionary<string, object> first =
                    awards["firstStrike"] as System.Collections.Generic.Dictionary<string, object>;
                System.Collections.Generic.Dictionary<string, object> missile =
                    map["missileKill"] as System.Collections.Generic.Dictionary<string, object>;
                System.Collections.Generic.Dictionary<string, object> aiGround =
                    map["aiGroundKill"] as System.Collections.Generic.Dictionary<string, object>;
                System.Collections.Generic.Dictionary<string, object> volumes =
                    map["soundVolumes"] as System.Collections.Generic.Dictionary<string, object>;
                Console.WriteLine("json=ok|" + awards.Count + "|" + multi["soundPath"] + "|" + first["enabled"] + "|" +
                    map["awardSoundsEnabled"] + "|" + missile["enabled"] + "|" + missile["soundPath"] + "|" +
                    aiGround["soundPath"] + "|" + volumes.Count + "|" + volumes["C:\\sounds\\a.m4a"]);

                string tempFile = Path.Combine(Path.GetTempPath(), "wtk-settings-roundtrip.json");
                File.WriteAllText(tempFile, sample.ToJson(), new UTF8Encoding(false));
                AppSettings round = AppSettings.Load(tempFile);
                Console.WriteLine("load=" + round.SoundPaths.Count + "|" + round.SoundVolumes["C:\\sounds\\a.m4a"] +
                    "|" + round.MissileKill.Enabled + "|" + round.AiGroundKill.SoundPath +
                    "|overlay=" + round.OverlayEnabled + "|" + round.OverlayOpacity + "|" + round.OverlayScale +
                    "|pos=" + round.OverlayCardDx + "," + round.OverlayCardDy + "," + round.OverlayCalloutDy);
                File.Delete(tempFile);

                // Per-file volume is multiplied with the global volume.
                string silent = Path.Combine(Path.GetTempPath(), "wtk-silence.wav");
                WriteSilentWav(silent, 0.2);
                KillSound probe = new KillSound();
                probe.Ensure(new string[] { silent }, "sequence", 100);
                probe.SetFileVolumes(new System.Collections.Generic.Dictionary<string, int> { { silent, 50 } });
                probe.PlayFile(silent);
                Thread.Sleep(120);
                System.Reflection.FieldInfo voicesField = typeof(KillSound).GetField("_voices",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                System.Reflection.FieldInfo filesField = typeof(KillSound).GetField("_voiceFiles",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                MediaPlayer[] voices = (MediaPlayer[])voicesField.GetValue(probe);
                string[] files = (string[])filesField.GetValue(probe);
                double gain = -1;
                for (int i = 0; i < voices.Length; i++)
                {
                    if (string.Equals(files[i], silent, StringComparison.OrdinalIgnoreCase))
                    {
                        gain = voices[i].Volume;
                        break;
                    }
                }
                Console.WriteLine("filevolume=" + gain.ToString("0.00") + "|" + voices.Length);

                string[] bundled = KillSound.BundledPaths;
                string pitched = KillSound.PitchPath(1, 6);
                Console.WriteLine("bundled=" + bundled.Length + "|" + File.Exists(bundled[0]) + "|" +
                    File.Exists(bundled[1]) + "|" + File.Exists(pitched));
                Console.WriteLine("categorydefaults=" + File.Exists(KillSound.BundledMissilePath) + "|" +
                    File.Exists(KillSound.BundledAiGroundPath));
                Console.WriteLine("awarddefaults=" + File.Exists(KillSound.BundledAwardDefaultPath("firstStrike")) +
                    "|" + (KillSound.BundledAwardDefaultPath("teamwork") == string.Empty));

                AppSettings awardProbe = new AppSettings();
                awardProbe.Normalize();
                awardProbe.Awards["firstStrike"].SoundPath = string.Empty;
                string awardFile = AwardCatalog.SoundPath(awardProbe, "firstStrike");
                Console.WriteLine("awardresolve=" + File.Exists(awardFile) + "|" + Path.GetFileName(awardFile));

                KillSound streak = new KillSound();
                streak.Ensure(new string[0], "sequence", 0);
                bool streakOk = streak.Play(6);
                Console.WriteLine("streak=" + streakOk + "|" + Path.GetFileName(streak.LastFile) + "|" +
                    streak.LastRatio.ToString("0.00"));
                streak.Dispose();

                try
                {
                    string custom = Path.Combine(Path.GetTempPath(), "wtk-custom-pitch.m4a");
                    File.Copy(KillSound.BundledPaths[0], custom, true);
                    PitchRenderer.Render(custom);
                    string cached6 = PitchRenderer.CachedPath(custom, 6);
                    KillSound customSound = new KillSound();
                    customSound.Ensure(new string[] { custom }, "sequence", 0);
                    customSound.Play(6);
                    Console.WriteLine("custompitch=" + (cached6 != null) + "|" +
                        Path.GetFileName(customSound.LastFile) + "|" + customSound.LastRatio.ToString("0.00"));
                    customSound.Dispose();
                    File.Delete(custom);

                    long freed = PitchRenderer.ClearCache();
                    Console.WriteLine("cacheclear=" + (freed > 0) + "|" + (PitchRenderer.CacheSizeBytes() == 0));
                }
                catch (Exception error)
                {
                    Console.WriteLine("custompitch=error:" + error.Message);
                }
                probe.Dispose();
                File.Delete(silent);
            }
            catch (Exception error)
            {
                Console.WriteLine("json=error|" + error.Message);
            }

            bool newerOk = UpdateChecker.IsNewer("1.6.1", "1.6.0")
                && !UpdateChecker.IsNewer("1.6.0", "1.6.0")
                && UpdateChecker.IsNewer("1.10.0", "1.9.9")
                && UpdateChecker.IsNewer("v2.0", "1.6.0.0")
                && !UpdateChecker.IsNewer("1.5.9", "1.6.0");
            Console.WriteLine("isnewer=" + (newerOk ? "ok" : "bad"));

            try
            {
                string payload = System.Reflection.Assembly.GetExecutingAssembly().Location;
                string zipPath = Path.Combine(Path.GetTempPath(), "wtk-selftest-update.zip");
                if (File.Exists(zipPath)) File.Delete(zipPath);
                using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(payload, "WtKillSounds/WtKillSounds.exe");
                }
                byte[] zipBytes = File.ReadAllBytes(zipPath);
                string manifest = "{\"version\":\"9.9.9\",\"url\":\"update.zip\",\"sha256\":\"" + HashFile(zipPath) +
                                  "\",\"size\":" + zipBytes.Length + ",\"notes\":\"self-test\"}";

                TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                Thread server = new Thread(new ThreadStart(delegate { Serve(listener, Encoding.UTF8.GetBytes(manifest), zipBytes); }));
                server.IsBackground = true;
                server.Start();

                string feed = "http://127.0.0.1:" + port.ToString() + "/update.json";
                UpdateInfo info = UpdateChecker.Check(feed);
                Console.WriteLine("check=" + (info != null ? info.Version : "null"));

                string error;
                string prepared = UpdateChecker.Prepare(info, out error);
                bool sameHash = prepared != null &&
                    string.Equals(HashFile(prepared), HashFile(payload), StringComparison.OrdinalIgnoreCase);
                Console.WriteLine("prepare=" + (prepared != null ? (sameHash ? "ok" : "hash-mismatch") : "error:" + error));
                listener.Stop();
            }
            catch (Exception error)
            {
                Console.WriteLine("prepare=error:" + error.Message);
            }

            try
            {
                AppSettings settings = AppSettings.Load();
                KillSound sound = new KillSound();
                sound.Ensure(settings.SoundPaths, settings.PlayMode, settings.Volume);
                using (AwardForm form = new AwardForm(settings, sound))
                {
                    form.Show();
                    Application.DoEvents();
                    Console.WriteLine("form=ok|" + AwardCatalog.All.Length + "|" + form.ClientSize.Width + "x" + form.ClientSize.Height);

                    try
                    {
                        Type formType = typeof(AwardForm);
                        TextBox searchBox = (TextBox)formType.GetField("_search",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(form);
                        Panel[] rows = (Panel[])formType.GetField("_rows",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(form);

                        searchBox.Text = "救星";
                        Application.DoEvents();
                        int visible = 0;
                        for (int i = 0; i < rows.Length; i++) if (rows[i].Visible) visible += 1;

                        searchBox.Text = string.Empty;
                        Application.DoEvents();
                        int restored = 0;
                        for (int i = 0; i < rows.Length; i++) if (rows[i].Visible) restored += 1;

                        Console.WriteLine("search=" + visible + "|" + restored + "|" + rows.Length);
                    }
                    catch (Exception error)
                    {
                        Console.WriteLine("search=error:" + error.Message);
                    }
                    string shot = Environment.GetEnvironmentVariable("WTK_SHOT");
                    if (!string.IsNullOrEmpty(shot))
                    {
                        using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                            bitmap.Save(shot, System.Drawing.Imaging.ImageFormat.Png);
                            Console.WriteLine("shot=" + shot);
                        }
                    }
                    form.Hide();
                }

                MainForm main = new MainForm();
                try
                {
                    main.Show();
                    Application.DoEvents();
                    string mainShot = Environment.GetEnvironmentVariable("WTK_SHOT_MAIN");
                    if (!string.IsNullOrEmpty(mainShot))
                    {
                        using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(main.Width, main.Height))
                        {
                            main.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, main.Width, main.Height));
                            bitmap.Save(mainShot, System.Drawing.Imaging.ImageFormat.Png);
                            Console.WriteLine("mainShot=" + mainShot);
                        }
                    }
                    main.Hide();
                }
                finally
                {
                    main.Dispose();
                }

                UpdateInfo fake = new UpdateInfo();
                fake.Version = "1.6.1";
                fake.Size = 240506;
                fake.Notes = "- 新增检查更新与一键升级\n- 修正了某处小问题\n- 更新后会自动重启程序";
                using (UpdateForm form = new UpdateForm(settings, fake))
                {
                    form.Show();
                    Application.DoEvents();
                    Console.WriteLine("updform=ok|" + form.ClientSize.Width + "x" + form.ClientSize.Height);
                    string shot = Environment.GetEnvironmentVariable("WTK_SHOT_UPDATE");
                    if (!string.IsNullOrEmpty(shot))
                    {
                        using (System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bitmap, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                            bitmap.Save(shot, System.Drawing.Imaging.ImageFormat.Png);
                            Console.WriteLine("updateShot=" + shot);
                        }
                    }
                    form.Hide();
                }

                sound.Dispose();
            }
            catch (Exception error)
            {
                Console.WriteLine("form=error|" + error.GetType().Name + "|" + error.Message);
            }
        }

        private static void WriteSilentWav(string path, double seconds)
        {
            int rate = 44100;
            int samples = (int)(rate * seconds);
            using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                int dataSize = samples * 2;
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataSize);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(rate);
                writer.Write(rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataSize);
                for (int i = 0; i < samples; i++) writer.Write((short)0);
            }
        }

        private static string HashFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("x2"));
                return text.ToString();
            }
        }

        private static void Serve(TcpListener listener, byte[] manifest, byte[] zip)
        {
            while (true)
            {
                Socket socket;
                try { socket = listener.AcceptSocket(); }
                catch { return; }
                try
                {
                    using (NetworkStream stream = new NetworkStream(socket))
                    {
                        StreamReader reader = new StreamReader(stream, Encoding.ASCII);
                        string requestLine = reader.ReadLine();
                        string line;
                        while (!string.IsNullOrEmpty(line = reader.ReadLine())) { }

                        bool wantsZip = requestLine != null &&
                                        requestLine.IndexOf("update.zip", StringComparison.Ordinal) >= 0;
                        byte[] body = wantsZip ? zip : manifest;
                        string type = wantsZip ? "application/zip" : "application/json";

                        byte[] header = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length +
                            "\r\nConnection: close\r\n\r\n");
                        stream.Write(header, 0, header.Length);
                        stream.Write(body, 0, body.Length);
                        stream.Flush();
                    }
                }
                catch { }
                finally
                {
                    try { socket.Close(); }
                    catch { }
                }
            }
        }
    }
}
