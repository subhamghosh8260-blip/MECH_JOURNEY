using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MechJourney
{
    internal static class Program
    {
        private const int MaxRequestBytes = 85 * 1024 * 1024;
        public static int ListeningPort { get; private set; }
        public static List<string> LanUrls { get; private set; }

        private static readonly Dictionary<string, string> MimeTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".html", "text/html; charset=utf-8" },
            { ".css",  "text/css; charset=utf-8" },
            { ".js",   "application/javascript; charset=utf-8" },
            { ".json", "application/json; charset=utf-8" },
            { ".jpg",  "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".png",  "image/png" },
            { ".svg",  "image/svg+xml" },
            { ".webp", "image/webp" },
            { ".ico",  "image/x-icon" },
            { ".pdf",  "application/pdf" },
            { ".woff2","font/woff2" },
            { ".woff", "font/woff" }
        };

        private static string _publicDir;
        private static Handlers _handlers;

        private static void Main(string[] args)
        {
            int requestedPort = 8080;
            bool openBrowser = false;
            string envPort = Environment.GetEnvironmentVariable("PORT");
            if (string.IsNullOrWhiteSpace(envPort))
                envPort = Environment.GetEnvironmentVariable("MECHJOURNEY_PORT");
            if (!string.IsNullOrWhiteSpace(envPort))
                int.TryParse(envPort, out requestedPort);

            foreach (string arg in args)
            {
                if (string.Equals(arg, "--open", StringComparison.OrdinalIgnoreCase))
                    openBrowser = true;
                else
                {
                    int parsed;
                    if (int.TryParse(arg, out parsed) && parsed > 0)
                        requestedPort = parsed;
                }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string cwd = Directory.GetCurrentDirectory();
            string rootDir = baseDir;
            if (File.Exists(Path.Combine(baseDir, "public", "index.html")))
                rootDir = baseDir;
            else if (File.Exists(Path.GetFullPath(Path.Combine(baseDir, "..", "public", "index.html"))))
                rootDir = Path.GetFullPath(Path.Combine(baseDir, ".."));
            else if (File.Exists(Path.Combine(cwd, "public", "index.html")))
                rootDir = cwd;

            _publicDir = Path.Combine(rootDir, "public");
            string dataDir = Environment.GetEnvironmentVariable("MECHJOURNEY_DATA_DIR");
            if (string.IsNullOrWhiteSpace(dataDir))
                dataDir = Path.Combine(rootDir, "data");
            string uploadsDir = Environment.GetEnvironmentVariable("MECHJOURNEY_UPLOADS_DIR");
            if (string.IsNullOrWhiteSpace(uploadsDir))
                uploadsDir = Path.Combine(rootDir, "uploads");

            var db = new Database(dataDir, uploadsDir);
            _handlers = new Handlers(db);

            int[] candidatePorts = new[] { requestedPort, 8081, 8082, 8085, 8090, 3000, 5000 };
            TcpListener ipv4Listener = null;
            TcpListener ipv6Listener = null;
            int port = requestedPort;
            bool boundAny = false;

            foreach (int cand in candidatePorts)
            {
                TcpListener v4 = null;
                TcpListener v6 = null;
                bool anyFlag = false;
                try
                {
                    v4 = new TcpListener(IPAddress.Any, cand);
                    v4.Start();
                    anyFlag = true;
                }
                catch
                {
                    v4 = null;
                    try
                    {
                        v4 = new TcpListener(IPAddress.Loopback, cand);
                        v4.Start();
                    }
                    catch
                    {
                        v4 = null;
                    }
                }

                if (v4 == null) continue;

                // Also ensure IPv6 loopback on the same port isn't hijacked by another process
                if (System.Net.Sockets.Socket.OSSupportsIPv6)
                {
                    try
                    {
                        v6 = new TcpListener(IPAddress.IPv6Loopback, cand);
                        v6.Start();
                    }
                    catch
                    {
                        try { v4.Stop(); } catch { }
                        v4 = null;
                        v6 = null;
                        continue;
                    }
                }

                ipv4Listener = v4;
                ipv6Listener = v6;
                port = cand;
                boundAny = anyFlag;
                break;
            }

            if (ipv4Listener == null)
            {
                Console.Error.WriteLine("Could not bind any port. Close other web servers and retry.");
                return;
            }

            ListeningPort = port;
            LanUrls = DiscoverLanUrls(port);

            Console.WriteLine("=================================================");
            Console.WriteLine("  MechJourney Server Running");
            Console.WriteLine("  Laptop:   http://localhost:" + port + "/");
            if (port != requestedPort)
            {
                Console.WriteLine("  (Note: Port " + requestedPort + " was busy, auto-switched to " + port + ")");
            }
            if (boundAny && LanUrls.Count > 0)
            {
                foreach (string url in LanUrls)
                {
                    Console.WriteLine("  Mobile:   " + url + "  (Same Wi-Fi)");
                }
            }
            Console.WriteLine("  Public:   " + _publicDir);
            Console.WriteLine("  Database: " + dataDir);
            Console.WriteLine("  Uploads:  " + uploadsDir);
            Console.WriteLine("=================================================");

            if (openBrowser)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("http://localhost:" + port + "/")
                    {
                        UseShellExecute = true
                    });
                }
                catch { }
            }

            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
                try { ipv4Listener.Stop(); } catch { }
                try { if (ipv6Listener != null) ipv6Listener.Stop(); } catch { }
            };

            if (ipv6Listener != null)
            {
                var v6 = ipv6Listener;
                ThreadPool.QueueUserWorkItem(_ => AcceptLoop(v6, cts.Token));
            }
            AcceptLoop(ipv4Listener, cts.Token);
        }

        private static void AcceptLoop(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
                catch (SocketException)
                {
                    if (token.IsCancellationRequested) break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("[Listener Error] " + ex.Message);
                }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            using (client)
            {
                client.ReceiveTimeout = 60000;
                client.SendTimeout = 120000;
                try
                {
                    using (NetworkStream stream = client.GetStream())
                    {
                        AppContext ctx;
                        try
                        {
                            ctx = MiniHttp.ReadRequest(stream, MaxRequestBytes);
                        }
                        catch (InvalidOperationException ex)
                        {
                            var errRes = new AppResponse
                            {
                                StatusCode = 413,
                                ContentType = "application/json; charset=utf-8"
                            };
                            errRes.AddHeader("Cache-Control", "no-store");
                            errRes.WriteBytes(Encoding.UTF8.GetBytes("{\"error\":\"" + ex.Message.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"}"));
                            MiniHttp.WriteResponse(stream, errRes);
                            return;
                        }
                        if (ctx == null) return;

                        ctx.Response.AddHeader("X-Content-Type-Options", "nosniff");
                        ctx.Response.AddHeader("X-Frame-Options", "SAMEORIGIN");
                        ctx.Response.AddHeader("Referrer-Policy", "strict-origin-when-cross-origin");

                        if (!_handlers.TryHandleApi(ctx))
                        {
                            ServeStatic(ctx);
                        }

                        MiniHttp.WriteResponse(stream, ctx.Response);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("[Client Error] " + ex.Message);
                }
            }
        }

        private static void ServeStatic(AppContext ctx)
        {
            string reqPath = ctx.Request.Path;
            if (string.IsNullOrEmpty(reqPath) || reqPath == "/")
                reqPath = "/index.html";

            string relPath = reqPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            string fullPublic = Path.GetFullPath(_publicDir);
            string targetPath = Path.GetFullPath(Path.Combine(fullPublic, relPath));

            if (!targetPath.StartsWith(fullPublic, StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = 403;
                ctx.Response.WriteBytes(Encoding.UTF8.GetBytes("Forbidden"));
                return;
            }

            if (!File.Exists(targetPath))
            {
                if (!Path.HasExtension(reqPath))
                {
                    targetPath = Path.Combine(fullPublic, "index.html");
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.ContentType = "text/plain; charset=utf-8";
                    ctx.Response.WriteBytes(Encoding.UTF8.GetBytes("404 Not Found"));
                    return;
                }
            }

            string ext = Path.GetExtension(targetPath);
            string mime;
            if (!MimeTypes.TryGetValue(ext, out mime))
                mime = "application/octet-stream";

            byte[] bytes = File.ReadAllBytes(targetPath);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = mime;
            if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase))
                ctx.Response.AddHeader("Cache-Control", "no-cache");
            else
                ctx.Response.AddHeader("Cache-Control", "public, max-age=3600");

            ctx.Response.WriteBytes(bytes);
        }

        private static List<string> DiscoverLanUrls(int port)
        {
            var urls = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation addr in props.UnicastAddresses)
                    {
                        if (addr.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(addr.Address))
                        {
                            string ip = addr.Address.ToString();
                            if (!ip.StartsWith("169.254."))
                            {
                                string u = "http://" + ip + ":" + port + "/";
                                if (!urls.Contains(u)) urls.Add(u);
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore network interface inspection issues in restricted sandboxes
            }
            return urls;
        }
    }
}
