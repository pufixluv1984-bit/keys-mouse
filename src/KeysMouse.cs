// Keys & Mouse: a tiny local helper that reads keyboard and mouse through Windows Raw Input
// (no hooks, no injection) and streams the events to an OBS browser source over a local WebSocket.
// Build with build.ps1 (uses the C# compiler that ships with Windows / .NET Framework 4).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Keys & Mouse")]
[assembly: AssemblyProduct("Keys & Mouse")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace KeysMouse
{
    static class Program
    {
        public static int Port = 16899;
        public static string DataDir;
        public static bool Ru;

        [STAThread]
        static void Main(string[] args)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--port") int.TryParse(args[i + 1], out Port);

            Ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
            bool created;
            var mutex = new Mutex(true, "KeysMouseOverlay.SingleInstance." + Port, out created);
            if (!created && Array.IndexOf(args, "--restarted") >= 0)
            {
                // the previous copy is closing after "Restart as administrator"
                try { created = mutex.WaitOne(8000); } catch (AbandonedMutexException) { created = true; }
            }
            if (!created) { OpenSettings(); return; }

            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeysMouse");
            Directory.CreateDirectory(DataDir);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var server = new Server(Port);
            try { server.Start(); }
            catch (SocketException)
            {
                MessageBox.Show(Ru
                    ? "Порт " + Port + " занят. Запустите с другим портом: KeysMouse.exe --port 16900"
                    : "Port " + Port + " is busy. Start with another port: KeysMouse.exe --port 16900",
                    "Keys & Mouse", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var input = new RawInputWindow(server);
            var tray = new Tray();
            Application.ApplicationExit += delegate { tray.Dispose(); };
            var watch = Elevation.IsElevated ? null : new ElevationWatcher(server, tray);
            Application.Run();
            GC.KeepAlive(input);
            GC.KeepAlive(watch);
            GC.KeepAlive(mutex);
        }

        public static string BaseUrl { get { return "http://127.0.0.1:" + Port; } }

        public static void OpenSettings()
        {
            // through explorer, so the browser never inherits administrator rights
            try { Process.Start("explorer.exe", BaseUrl + "/settings"); } catch { }
        }

        public static void RestartAsAdmin()
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, "--restarted --port " + Port);
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                Application.Exit();
            }
            catch { } // the user said No in the UAC prompt: keep running as is
        }
    }

    // ---------------------------------------------------------------- administrator rights
    // Windows does not pass input from a program running as administrator (many games with
    // anti-cheat) to a normal one. We notice that and offer to restart with the same rights.
    static class Elevation
    {
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int cls, out int value, int len, out int ret);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);

        public static readonly bool IsElevated = Check(Process.GetCurrentProcess().Id) == true;

        // true = elevated, false = normal, null = unknown
        public static bool? Check(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                IntPtr t;
                if (!OpenProcessToken(h, 8, out t)) return null; // TOKEN_QUERY
                try { int v, r; return GetTokenInformation(t, 20, out v, 4, out r) ? v != 0 : (bool?)null; } // TokenElevation
                finally { CloseHandle(t); }
            }
            finally { CloseHandle(h); }
        }
    }

    class ElevationWatcher
    {
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        IntPtr lastWnd;
        int warnedPid;

        public ElevationWatcher(Server server, Tray tray)
        {
            int self = Process.GetCurrentProcess().Id;
            timer.Interval = 1500; // one cheap check, only when the active window changes
            timer.Tick += delegate
            {
                IntPtr w = Elevation.GetForegroundWindow();
                if (w == lastWnd || w == IntPtr.Zero) return;
                lastWnd = w;
                int pid; Elevation.GetWindowThreadProcessId(w, out pid);
                if (pid == self || pid == warnedPid) return;
                bool? e = Elevation.Check(pid);
                if (e != false) // elevated, or protected so much that we cannot even ask
                {
                    string name = "";
                    try { name = Process.GetProcessById(pid).ProcessName; } catch { }
                    if (name == "explorer" || name == "") return;
                    warnedPid = pid;
                    server.NeedAdmin = name;
                    server.Broadcast("{\"t\":\"admin\",\"app\":\"" + name.Replace("\"", "") + "\"}");
                    tray.TipAdmin(name);
                }
            };
            timer.Start();
        }
    }

    // ---------------------------------------------------------------- tray
    class Tray : IDisposable
    {
        readonly NotifyIcon icon;

        public Tray()
        {
            bool ru = Program.Ru;
            var menu = new ContextMenuStrip();
            menu.Items.Add(ru ? "Открыть настройки" : "Open settings", null, delegate { Program.OpenSettings(); });
            menu.Items.Add(ru ? "Скопировать ссылку для OBS" : "Copy OBS link", null, delegate
            {
                try { Clipboard.SetText(Program.BaseUrl + "/overlay"); } catch { }
            });
            if (!Elevation.IsElevated)
                menu.Items.Add(ru ? "Перезапустить от администратора" : "Restart as administrator", null, delegate { Program.RestartAsAdmin(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(ru ? "Выход" : "Exit", null, delegate { Application.Exit(); });

            icon = new NotifyIcon();
            icon.Icon = MakeIcon();
            icon.Text = "Keys & Mouse";
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate { Program.OpenSettings(); };
            icon.Visible = true;
            icon.ShowBalloonTip(3000, "Keys & Mouse",
                ru ? "Работает в трее. Ссылка для OBS: " + Program.BaseUrl + "/overlay"
                   : "Running in the tray. OBS link: " + Program.BaseUrl + "/overlay", ToolTipIcon.None);
            icon.BalloonTipClicked += delegate { if (adminTip) Program.RestartAsAdmin(); };
        }

        bool adminTip;

        public void TipAdmin(string app)
        {
            adminTip = true;
            bool ru = Program.Ru;
            icon.ShowBalloonTip(8000, "Keys & Mouse",
                ru ? app + " запущен от администратора, поэтому нажатия в нём не видны. Нажми сюда, чтобы перезапустить Keys & Mouse от администратора."
                   : app + " runs as administrator, so its input is hidden. Click here to restart Keys & Mouse as administrator.",
                ToolTipIcon.Warning);
        }

        static Icon MakeIcon()
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var path = Rounded(new Rectangle(2, 4, 28, 24), 6))
                using (var b = new SolidBrush(Color.FromArgb(44, 44, 46)))
                    g.FillPath(b, path);
                using (var path = Rounded(new Rectangle(8, 9, 16, 12), 4))
                using (var b = new SolidBrush(Color.FromArgb(10, 132, 255)))
                    g.FillPath(b, path);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        static GraphicsPath Rounded(Rectangle r, int rad)
        {
            var p = new GraphicsPath();
            int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }

    // ---------------------------------------------------------------- raw input
    class RawInputWindow : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort usUsagePage; public ushort usUsage; public uint dwFlags; public IntPtr hwndTarget; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        const int WM_INPUT = 0x00FF;
        const uint RID_INPUT = 0x10000003;
        const uint RIDEV_INPUTSINK = 0x00000100;
        const int RIM_TYPEMOUSE = 0, RIM_TYPEKEYBOARD = 1;

        readonly Server server;
        readonly int headerSize = 8 + 2 * IntPtr.Size;
        IntPtr buffer = Marshal.AllocHGlobal(256);
        uint bufferSize = 256;
        readonly HashSet<int> down = new HashSet<int>();
        int accX, accY;
        readonly System.Windows.Forms.Timer flush;

        public RawInputWindow(Server server)
        {
            this.server = server;
            CreateHandle(new CreateParams { Caption = "KeysMouseRawInput" });
            var devs = new RAWINPUTDEVICE[2];
            devs[0].usUsagePage = 1; devs[0].usUsage = 2; devs[0].dwFlags = RIDEV_INPUTSINK; devs[0].hwndTarget = Handle; // mouse
            devs[1].usUsagePage = 1; devs[1].usUsage = 6; devs[1].dwFlags = RIDEV_INPUTSINK; devs[1].hwndTarget = Handle; // keyboard
            if (!RegisterRawInputDevices(devs, 2, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                MessageBox.Show("RegisterRawInputDevices failed: " + Marshal.GetLastWin32Error(), "Keys & Mouse");

            // Mouse movement is batched: ~60 messages per second at most, nothing when the mouse is still.
            flush = new System.Windows.Forms.Timer();
            flush.Interval = 16;
            flush.Tick += delegate
            {
                if (accX == 0 && accY == 0) return;
                server.Broadcast("{\"t\":\"m\",\"x\":" + accX + ",\"y\":" + accY + ",\"c\":" +
                                 ((long)server.TotalCounts).ToString(CultureInfo.InvariantCulture) + "}");
                accX = 0; accY = 0;
            };
            flush.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT) { try { OnRaw(m.LParam); } catch { } }
            base.WndProc(ref m);
        }

        void OnRaw(IntPtr hRaw)
        {
            uint size = 0;
            GetRawInputData(hRaw, RID_INPUT, IntPtr.Zero, ref size, (uint)headerSize);
            if (size == 0) return;
            if (size > bufferSize) { Marshal.FreeHGlobal(buffer); buffer = Marshal.AllocHGlobal((int)size); bufferSize = size; }
            if (GetRawInputData(hRaw, RID_INPUT, buffer, ref size, (uint)headerSize) == unchecked((uint)-1)) return;

            int type = Marshal.ReadInt32(buffer, 0);
            IntPtr data = buffer + headerSize;
            if (type == RIM_TYPEKEYBOARD) Keyboard(data);
            else if (type == RIM_TYPEMOUSE) Mouse(data);
        }

        void Keyboard(IntPtr d)
        {
            int make = (ushort)Marshal.ReadInt16(d, 0);
            int flags = (ushort)Marshal.ReadInt16(d, 2);
            int vk = (ushort)Marshal.ReadInt16(d, 6);
            if (vk == 0xFF || make == 0) return;        // fake keys from E0/E1 sequences
            int sc = make | ((flags & 2) != 0 ? 0xE000 : 0);
            bool isDown = (flags & 1) == 0;
            if (isDown) { if (!down.Add(sc)) return; } // ignore auto-repeat
            else if (!down.Remove(sc)) return;
            server.Broadcast("{\"t\":\"k\",\"sc\":" + sc + ",\"vk\":" + vk + ",\"d\":" + (isDown ? 1 : 0) + "}");
        }

        void Mouse(IntPtr d)
        {
            int usFlags = (ushort)Marshal.ReadInt16(d, 0);
            int bf = (ushort)Marshal.ReadInt16(d, 4);
            short bd = Marshal.ReadInt16(d, 6);
            int x = Marshal.ReadInt32(d, 12), y = Marshal.ReadInt32(d, 16);

            if ((usFlags & 1) == 0 && (x != 0 || y != 0)) // relative motion only
            {
                accX += x; accY += y;
                server.TotalCounts += Math.Sqrt((double)x * x + (double)y * y);
            }
            if (bf == 0) return;
            Btn(bf, 0x0001, 0x0002, 1);
            Btn(bf, 0x0004, 0x0008, 2);
            Btn(bf, 0x0010, 0x0020, 3);
            Btn(bf, 0x0040, 0x0080, 4);
            Btn(bf, 0x0100, 0x0200, 5);
            if ((bf & 0x0400) != 0 && bd != 0)
            {
                int ticks = Math.Max(1, Math.Abs(bd) / 120);
                server.Broadcast("{\"t\":\"w\",\"d\":" + (bd > 0 ? 1 : -1) + ",\"n\":" + ticks + "}");
            }
        }

        void Btn(int bf, int downBit, int upBit, int b)
        {
            if ((bf & downBit) != 0) server.Broadcast("{\"t\":\"b\",\"b\":" + b + ",\"d\":1}");
            if ((bf & upBit) != 0) server.Broadcast("{\"t\":\"b\",\"b\":" + b + ",\"d\":0}");
        }
    }

    // ---------------------------------------------------------------- local HTTP + WebSocket server
    class Server
    {
        readonly int port;
        TcpListener listener;
        readonly List<Client> clients = new List<Client>();
        public double TotalCounts;
        static readonly long Boot = DateTime.UtcNow.Ticks / 10000; // pages reload when this changes
        public volatile string NeedAdmin; // name of an elevated app we cannot see, if any

        class Client
        {
            public NetworkStream Stream;
            public readonly BlockingCollection<byte[]> Queue = new BlockingCollection<byte[]>(256);
            public volatile bool Dead;
        }

        public Server(int port) { this.port = port; }

        public void Start()
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            var t = new Thread(AcceptLoop); t.IsBackground = true; t.Start();
        }

        void AcceptLoop()
        {
            while (true)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); } catch { return; }
                var t = new Thread(delegate () { try { Serve(c); } catch { } finally { try { c.Close(); } catch { } } });
                t.IsBackground = true; t.Start();
            }
        }

        public void Broadcast(string json)
        {
            byte[] frame = Frame(Encoding.UTF8.GetBytes(json));
            lock (clients)
                foreach (var c in clients)
                    try { if (!c.Dead && !c.Queue.TryAdd(frame)) c.Dead = true; } // a stuck client never slows input down
                    catch (InvalidOperationException) { c.Dead = true; }
        }

        static byte[] Frame(byte[] payload)
        {
            int n = payload.Length;
            byte[] head;
            if (n < 126) head = new byte[] { 0x81, (byte)n };
            else if (n < 65536) head = new byte[] { 0x81, 126, (byte)(n >> 8), (byte)n };
            else
            {
                head = new byte[10]; head[0] = 0x81; head[1] = 127;
                for (int i = 0; i < 8; i++) head[9 - i] = (byte)((long)n >> (8 * i));
            }
            var f = new byte[head.Length + n];
            Buffer.BlockCopy(head, 0, f, 0, head.Length);
            Buffer.BlockCopy(payload, 0, f, head.Length, n);
            return f;
        }

        // ---- request handling
        void Serve(TcpClient tcp)
        {
            tcp.NoDelay = true;
            var s = tcp.GetStream();
            string head = ReadHead(s);
            if (head == null) return;
            var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' ');
            if (first.Length < 2) return;
            string method = first[0], path = first[1];
            int q = path.IndexOf('?'); if (q >= 0) path = path.Substring(0, q);
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c > 0) h[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
            }

            // Only this machine's pages may talk to us (blocks DNS rebinding and other websites).
            string host; h.TryGetValue("Host", out host);
            if (host != "127.0.0.1:" + port && host != "localhost:" + port) { Reply(s, 403, "text/plain", Encoding.UTF8.GetBytes("Forbidden")); return; }
            string origin;
            if (h.TryGetValue("Origin", out origin) && origin != "http://127.0.0.1:" + port && origin != "http://localhost:" + port)
            { Reply(s, 403, "text/plain", Encoding.UTF8.GetBytes("Forbidden")); return; }

            if (path == "/ws") { WebSocket(s, h); return; }

            byte[] body = new byte[0];
            string cl;
            if (h.TryGetValue("Content-Length", out cl))
            {
                int len; int.TryParse(cl, out len);
                if (len < 0 || len > 16 * 1024 * 1024) { Reply(s, 413, "text/plain", new byte[0]); return; }
                body = ReadExact(s, len);
                if (body == null) return;
            }

            string cfgFile = Path.Combine(Program.DataDir, "config.json");
            string padFile = Path.Combine(Program.DataDir, "pad.bin");
            string padType = Path.Combine(Program.DataDir, "pad.type");
            string srcFile = Path.Combine(Program.DataDir, "pad.src.bin");
            string srcType = Path.Combine(Program.DataDir, "pad.src.type");

            if (method == "GET" && (path == "/" || path == "/settings")) Res(s, "settings.html", "text/html; charset=utf-8");
            else if (method == "GET" && path == "/overlay") Res(s, "overlay.html", "text/html; charset=utf-8");
            else if (method == "GET" && path == "/widget.js") Res(s, "widget.js", "text/javascript; charset=utf-8");
            else if (method == "GET" && path == "/config")
                Reply(s, 200, "application/json", File.Exists(cfgFile) ? File.ReadAllBytes(cfgFile) : Encoding.UTF8.GetBytes("{}"));
            else if (method == "POST" && path == "/config")
            {
                string json = Encoding.UTF8.GetString(body).Trim();
                if (!json.StartsWith("{") || !json.EndsWith("}") || body.Length > 65536) { Reply(s, 400, "text/plain", new byte[0]); return; }
                File.WriteAllText(cfgFile, json, new UTF8Encoding(false));
                Broadcast("{\"t\":\"cfg\",\"cfg\":" + json + "}");
                Reply(s, 204, null, null);
            }
            else if (method == "GET" && path == "/pad")
            {
                if (!File.Exists(padFile)) { Reply(s, 404, "text/plain", new byte[0]); return; }
                Reply(s, 200, File.Exists(padType) ? File.ReadAllText(padType) : "image/png", File.ReadAllBytes(padFile));
            }
            else if (method == "GET" && path == "/pad/src")
            {
                // the uncropped original, so the area can be picked again later; older installs have only pad.bin
                string f = File.Exists(srcFile) ? srcFile : padFile, t = File.Exists(srcFile) ? srcType : padType;
                if (!File.Exists(f)) { Reply(s, 404, "text/plain", new byte[0]); return; }
                Reply(s, 200, File.Exists(t) ? File.ReadAllText(t) : "image/png", File.ReadAllBytes(f));
            }
            else if (method == "POST" && path == "/pad/src")
            {
                string ct; h.TryGetValue("Content-Type", out ct);
                if (ct == null || !ct.StartsWith("image/") || body.Length == 0) { Reply(s, 400, "text/plain", new byte[0]); return; }
                File.WriteAllBytes(srcFile, body);
                File.WriteAllText(srcType, ct.Split(';')[0]);
                Reply(s, 204, null, null);
            }
            else if (method == "POST" && path == "/pad")
            {
                string ct; h.TryGetValue("Content-Type", out ct);
                if (ct == null || !ct.StartsWith("image/") || body.Length == 0) { Reply(s, 400, "text/plain", new byte[0]); return; }
                if (!File.Exists(srcFile) && File.Exists(padFile)) { File.Copy(padFile, srcFile); if (File.Exists(padType)) File.Copy(padType, srcType, true); }
                File.WriteAllBytes(padFile, body);
                File.WriteAllText(padType, ct.Split(';')[0]);
                Broadcast("{\"t\":\"pad\",\"v\":" + DateTime.UtcNow.Ticks + "}");
                Reply(s, 204, null, null);
            }
            else if (method == "DELETE" && path == "/pad")
            {
                if (File.Exists(padFile)) File.Delete(padFile);
                if (File.Exists(srcFile)) File.Delete(srcFile);
                Broadcast("{\"t\":\"pad\",\"v\":0}");
                Reply(s, 204, null, null);
            }
            else Reply(s, 404, "text/plain", Encoding.UTF8.GetBytes("Not found"));
        }

        static void Res(NetworkStream s, string name, string type)
        {
            using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (r == null) { Reply(s, 404, "text/plain", new byte[0]); return; }
                var ms = new MemoryStream(); r.CopyTo(ms);
                Reply(s, 200, type, ms.ToArray());
            }
        }

        static void Reply(NetworkStream s, int code, string type, byte[] body)
        {
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(code == 200 ? " OK" : code == 204 ? " No Content" : " Error").Append("\r\n");
            if (type != null) sb.Append("Content-Type: ").Append(type).Append("\r\n");
            sb.Append("Content-Length: ").Append(body == null ? 0 : body.Length).Append("\r\n");
            sb.Append("Cache-Control: no-store\r\nConnection: close\r\n\r\n");
            var hb = Encoding.ASCII.GetBytes(sb.ToString());
            s.Write(hb, 0, hb.Length);
            if (body != null && body.Length > 0) s.Write(body, 0, body.Length);
            s.Flush();
        }

        static string ReadHead(NetworkStream s)
        {
            var buf = new List<byte>(1024);
            int b;
            while ((b = s.ReadByte()) != -1)
            {
                buf.Add((byte)b);
                int n = buf.Count;
                if (n >= 4 && buf[n - 4] == 13 && buf[n - 3] == 10 && buf[n - 2] == 13 && buf[n - 1] == 10)
                    return Encoding.ASCII.GetString(buf.ToArray(), 0, n - 4);
                if (n > 16384) return null;
            }
            return null;
        }

        static byte[] ReadExact(Stream s, int len)
        {
            var b = new byte[len]; int off = 0;
            while (off < len) { int r = s.Read(b, off, len - off); if (r <= 0) return null; off += r; }
            return b;
        }

        void WebSocket(NetworkStream s, Dictionary<string, string> h)
        {
            string key;
            if (!h.TryGetValue("Sec-WebSocket-Key", out key)) { Reply(s, 400, "text/plain", new byte[0]); return; }
            string accept;
            using (var sha = SHA1.Create())
                accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var resp = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
            s.Write(resp, 0, resp.Length);

            var client = new Client { Stream = s };
            client.Queue.Add(Frame(Encoding.UTF8.GetBytes("{\"t\":\"hello\",\"b\":" + Boot + ",\"c\":" + ((long)TotalCounts).ToString(CultureInfo.InvariantCulture) + "}")));
            string na = NeedAdmin;
            if (na != null) client.Queue.Add(Frame(Encoding.UTF8.GetBytes("{\"t\":\"admin\",\"app\":\"" + na.Replace("\"", "") + "\"}")));
            lock (clients) clients.Add(client);

            var writer = new Thread(delegate ()
            {
                try
                {
                    foreach (var f in client.Queue.GetConsumingEnumerable())
                    {
                        if (client.Dead) break;
                        s.Write(f, 0, f.Length);
                    }
                }
                catch { }
                client.Dead = true;
                try { s.Close(); } catch { }
            });
            writer.IsBackground = true; writer.Start();

            try
            {
                // We expect nothing from the page; read frames only to notice close.
                while (!client.Dead)
                {
                    int b0 = s.ReadByte(), b1 = s.ReadByte();
                    if (b0 < 0 || b1 < 0) break;
                    int op = b0 & 0x0F; long len = b1 & 0x7F;
                    if (len == 126) { var e = ReadExact(s, 2); if (e == null) break; len = (e[0] << 8) | e[1]; }
                    else if (len == 127) { var e = ReadExact(s, 8); if (e == null) break; len = 0; for (int i = 0; i < 8; i++) len = (len << 8) | e[i]; }
                    if (len > 65536) break;
                    if ((b1 & 0x80) != 0 && ReadExact(s, 4) == null) break;
                    if (len > 0 && ReadExact(s, (int)len) == null) break;
                    if (op == 0x8) break;
                }
            }
            catch { }
            client.Dead = true;
            client.Queue.CompleteAdding();
            lock (clients) clients.Remove(client);
        }
    }
}
