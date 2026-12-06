using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HaTaskbar
{
    // Anmeldung ueber die normale HA-Anmeldeseite im Browser. Das Passwort sieht nur Home Assistant.
    public static class Login
    {
        const int Port = 47823;
        public static readonly string ClientId = "http://127.0.0.1:" + Port + "/";
        static readonly string Redirect = ClientId + "callback";

        public static async Task<string> Run(string url, CancellationToken ct)
        {
            var rnd = new byte[24];
            using (var g = RandomNumberGenerator.Create()) g.GetBytes(rnd);
            string state = BitConverter.ToString(rnd).Replace("-", "");

            var listener = new TcpListener(IPAddress.Loopback, Port);
            listener.Start();
            try
            {
                using (ct.Register(listener.Stop))
                {
                    Process.Start(url + "/auth/authorize?response_type=code&client_id=" + Uri.EscapeDataString(ClientId) +
                        "&redirect_uri=" + Uri.EscapeDataString(Redirect) + "&state=" + state);
                    while (true)
                    {
                        TcpClient c;
                        try { c = await listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                        catch (Exception) { ct.ThrowIfCancellationRequested(); throw; }
                        string code;
                        using (c) code = await Answer(c, state).ConfigureAwait(false);
                        if (code == null) continue;
                        var d = await HaClient.Token(url, new Dictionary<string, string> {
                            { "grant_type", "authorization_code" }, { "code", code }, { "client_id", ClientId } }, ct).ConfigureAwait(false);
                        return "refresh:" + (string)d["refresh_token"];
                    }
                }
            }
            finally { listener.Stop(); }
        }

        static async Task<string> Answer(TcpClient c, string state)
        {
            try
            {
                NetworkStream s = c.GetStream();
                var buf = new byte[8192];
                Task<int> read = s.ReadAsync(buf, 0, buf.Length);
                // Browser oeffnen manchmal Verbindungen auf Vorrat, ohne etwas zu senden.
                if (await Task.WhenAny(read, Task.Delay(3000)).ConfigureAwait(false) != read) return null;
                string line = Encoding.ASCII.GetString(buf, 0, read.Result).Split('\r')[0];
                Match code = Regex.Match(line, @"^GET /callback\?(?:.*&)?code=([^& ]+)");
                Match st = Regex.Match(line, @"[?&]state=([^& ]+)");
                bool ok = code.Success && st.Success && st.Groups[1].Value == state;
                byte[] body = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>HA Taskleiste</title>" +
                    "<body style='font:18px Segoe UI;text-align:center;margin-top:20vh'>" +
                    (ok ? L.T("Anmeldung angekommen. Du kannst diesen Tab schließen.") : L.T("Ungültige Anfrage.")));
                byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + (ok ? "200 OK" : "404 Not Found") +
                    "\r\nContent-Type: text/html; charset=utf-8\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n");
                await s.WriteAsync(head, 0, head.Length).ConfigureAwait(false);
                await s.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
                return ok ? Uri.UnescapeDataString(code.Groups[1].Value) : null;
            }
            catch (IOException) { return null; }
            catch (AggregateException) { return null; }
        }
    }
}
