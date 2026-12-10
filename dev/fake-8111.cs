using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace WtKillSounds
{
    /// <summary>
    /// Minimal stand-in for the War Thunder 8111 endpoint used by the
    /// end-to-end test. It answers /indicators and /hudmsg and pushes a scripted
    /// kill / double-kill / death sequence as time passes.
    /// </summary>
    internal static class Fake8111
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        private static void Main(string[] args)
        {
            int port = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 8111;
            TcpListener listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            Console.WriteLine("fake 8111 listening on " + port);
            while (true)
            {
                try
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        string request = ReadHeaders(stream);
                        if (request == null) continue;
                        string path = RequestPath(request);
                        string body = path.IndexOf("/indicators", StringComparison.Ordinal) >= 0
                            ? "{\"valid\":true}"
                            : HudJson();
                        byte[] payload = Encoding.UTF8.GetBytes(body);
                        string head = "HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\n" +
                                      "Content-Length: " + payload.Length.ToString(CultureInfo.InvariantCulture) +
                                      "\r\nConnection: close\r\n\r\n";
                        byte[] headBytes = Encoding.ASCII.GetBytes(head);
                        stream.Write(headBytes, 0, headBytes.Length);
                        stream.Write(payload, 0, payload.Length);
                        stream.Flush();
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("fake 8111: " + ex.Message);
                    Thread.Sleep(100);
                }
            }
        }

        private static string RequestPath(string request)
        {
            string[] lines = request.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string[] parts = lines[0].Split(' ');
            return parts.Length >= 2 ? parts[1] : "/";
        }

        /// <summary>
        /// Reads the whole header block. Leaving unread bytes in the socket
        /// makes the close a reset, and HttpWebRequest then reports a
        /// connection failure instead of the JSON body.
        /// </summary>
        private static string ReadHeaders(NetworkStream stream)
        {
            StringBuilder line = new StringBuilder();
            int matched = 0;
            int value;
            while ((value = stream.ReadByte()) >= 0)
            {
                if (value == '\r')
                {
                    continue;
                }
                if (value == '\n')
                {
                    matched++;
                    if (matched == 2) break;
                    line.Append('\n');
                    continue;
                }
                matched = 0;
                line.Append((char)value);
                if (line.Length > 16384) break;
            }
            string text = line.ToString();
            return text.Length == 0 ? null : text;
        }

        private static string HudJson()
        {
            double t = Clock.Elapsed.TotalSeconds;
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"damage\":[");
            // Baseline rows: the first poll consumes them without replaying
            // anything, exactly like a fresh battle in the real client.
            for (int i = 1; i <= 10; i++)
            {
                if (i > 1) sb.Append(',');
                sb.Append("{\"id\":").Append(i).Append(",\"msg\":\"Baseline row ").Append(i).Append("\",\"sender\":\"\"}");
            }
            int id = 11;
            if (t >= 2.0)
            {
                AppendRow(sb, id++,
                    "TestPilot (F-4E Phantom II) shot down Taras (F-15EX)");
            }
            if (t >= 3.6)
            {
                AppendRow(sb, id++,
                    "TestPilot (F-4E Phantom II) destroyed Inna (Pz.IV G)");
            }
            if (t >= 5.0)
            {
                AppendRow(sb, id++,
                    "TestPilot (F-4E Phantom II) destroyed Arkhip (T-34-85)");
            }
            if (t >= 15.0)
            {
                AppendRow(sb, id++,
                    "EnemyAce (MiG-21 SMT) shot down TestPilot (F-4E Phantom II)");
            }
            sb.Append("],\"events\":[]}");
            return sb.ToString();
        }

        private static void AppendRow(StringBuilder sb, int id, string message)
        {
            sb.Append(",{\"id\":").Append(id)
              .Append(",\"msg\":\"").Append(message)
              .Append("\",\"sender\":\"\"}");
        }
    }
}
