using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using BreakReminder.Models;

namespace BreakReminder.Services
{
    public class WebServer : IDisposable
    {
        private readonly Func<string> _getStateJson;
        private readonly Func<string, string> _handleAction;
        private readonly Func<string, string> _handleSaveSettings;
        private readonly Func<string> _getTipsJson;

        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _boundPort;
        private byte[] _cachedHtmlBytes;

        public int Port
        {
            get { return _boundPort; }
        }

        public string BaseUrl
        {
            get { return string.Format("http://127.0.0.1:{0}", _boundPort); }
        }

        public bool IsRunning
        {
            get { return _running; }
        }

        public WebServer(
            Func<string> getStateJson,
            Func<string, string> handleAction,
            Func<string, string> handleSaveSettings,
            Func<string> getTipsJson)
        {
            _getStateJson = getStateJson;
            _handleAction = handleAction;
            _handleSaveSettings = handleSaveSettings;
            _getTipsJson = getTipsJson;
        }

        public bool Start(int preferredPort)
        {
            if (_running) return true;

            LoadEmbeddedHtml();

            int port = preferredPort;
            for (int attempt = 0; attempt < 15; attempt++)
            {
                try
                {
                    TcpListener listener = new TcpListener(IPAddress.Loopback, port);
                    listener.Start();
                    _listener = listener;
                    _boundPort = port;
                    _running = true;

                    _acceptThread = new Thread(AcceptLoop);
                    _acceptThread.IsBackground = true;
                    _acceptThread.Start();
                    return true;
                }
                catch
                {
                    port++;
                }
            }
            return false;
        }

        private void LoadEmbeddedHtml()
        {
            // Prefer adjacent frontend\index.html if present (handy for dev tweaking), else embedded resource
            try
            {
                string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string[] candidates = new string[]
                {
                    Path.Combine(exeDir, "frontend", "index.html"),
                    Path.Combine(exeDir, "..", "frontend", "index.html")
                };
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (File.Exists(candidates[i]))
                    {
                        _cachedHtmlBytes = File.ReadAllBytes(candidates[i]);
                        return;
                    }
                }
            }
            catch
            {
                // Ignore disk probe
            }

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("BreakReminder.frontend.index.html"))
                {
                    if (s != null)
                    {
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            _cachedHtmlBytes = ms.ToArray();
                            return;
                        }
                    }
                }
            }
            catch
            {
                // Ignore
            }

            _cachedHtmlBytes = Encoding.UTF8.GetBytes("<html><body><h3>BreakReminder Web UI resource not found.</h3></body></html>");
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(HandleClient, client);
                }
                catch (SocketException)
                {
                    if (!_running) break;
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleClient(object state)
        {
            TcpClient client = state as TcpClient;
            if (client == null) return;

            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;

                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    string method;
                    string path;
                    string body;
                    if (!ReadHttpRequest(stream, out method, out path, out body))
                    {
                        return;
                    }

                    // Strip query string
                    int qIdx = path.IndexOf('?');
                    string cleanPath = qIdx >= 0 ? path.Substring(0, qIdx) : path;

                    if (method == "OPTIONS")
                    {
                        WriteResponse(stream, 204, "No Content", "text/plain; charset=utf-8", new byte[0]);
                        return;
                    }

                    if (method == "GET" && (cleanPath == "/" || cleanPath == "/index.html"))
                    {
                        WriteResponse(stream, 200, "OK", "text/html; charset=utf-8", _cachedHtmlBytes);
                        return;
                    }

                    if (method == "GET" && cleanPath == "/api/state")
                    {
                        string json = _getStateJson != null ? _getStateJson() : "{}";
                        WriteResponse(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
                        return;
                    }

                    if (method == "GET" && cleanPath == "/api/tips")
                    {
                        string json = _getTipsJson != null ? _getTipsJson() : "[]";
                        WriteResponse(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
                        return;
                    }

                    if (method == "POST" && cleanPath == "/api/action")
                    {
                        string json = _handleAction != null ? _handleAction(body) : "{\"ok\":false}";
                        WriteResponse(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
                        return;
                    }

                    if (method == "POST" && cleanPath == "/api/settings")
                    {
                        string json = _handleSaveSettings != null ? _handleSaveSettings(body) : "{\"ok\":false}";
                        WriteResponse(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
                        return;
                    }

                    byte[] notFound = Encoding.UTF8.GetBytes("{\"error\":\"Not Found\"}");
                    WriteResponse(stream, 404, "Not Found", "application/json; charset=utf-8", notFound);
                }
            }
            catch
            {
                // Client disconnected or malformed request
            }
        }

        private static bool ReadHttpRequest(NetworkStream stream, out string method, out string path, out string body)
        {
            method = "";
            path = "/";
            body = "";

            byte[] buffer = new byte[8192];
            using (MemoryStream ms = new MemoryStream())
            {
                int headerEnd = -1;
                int contentLength = 0;

                while (ms.Length < 262144)
                {
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0) break;
                    ms.Write(buffer, 0, read);

                    byte[] data = ms.ToArray();
                    if (headerEnd < 0)
                    {
                        headerEnd = FindHeaderEnd(data);
                        if (headerEnd >= 0)
                        {
                            string headerText = Encoding.ASCII.GetString(data, 0, headerEnd);
                            contentLength = ParseContentLength(headerText);
                        }
                    }

                    if (headerEnd >= 0)
                    {
                        int bodyStart = headerEnd + 4;
                        if (data.Length - bodyStart >= contentLength)
                        {
                            string headerText = Encoding.ASCII.GetString(data, 0, headerEnd);
                            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                            if (lines.Length == 0) return false;

                            string[] parts = lines[0].Split(' ');
                            if (parts.Length < 2) return false;
                            method = parts[0].ToUpperInvariant();
                            path = parts[1];

                            if (contentLength > 0)
                            {
                                body = Encoding.UTF8.GetString(data, bodyStart, contentLength);
                            }
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static int FindHeaderEnd(byte[] data)
        {
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                {
                    return i;
                }
            }
            return -1;
        }

        private static int ParseContentLength(string headerText)
        {
            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                {
                    string name = lines[i].Substring(0, colon).Trim();
                    if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        int len;
                        if (int.TryParse(lines[i].Substring(colon + 1).Trim(), out len) && len > 0)
                        {
                            return len;
                        }
                    }
                }
            }
            return 0;
        }

        private static void WriteResponse(NetworkStream stream, int code, string reason, string contentType, byte[] payload)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("HTTP/1.1 {0} {1}\r\n", code, reason);
            sb.AppendFormat("Content-Type: {0}\r\n", contentType);
            sb.AppendFormat("Content-Length: {0}\r\n", payload.Length);
            sb.Append("Cache-Control: no-store, no-cache, must-revalidate\r\n");
            sb.Append("Connection: close\r\n\r\n");

            byte[] headers = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(headers, 0, headers.Length);
            if (payload.Length > 0)
            {
                stream.Write(payload, 0, payload.Length);
            }
            stream.Flush();
        }

        public static string SerializeStatePayload(BreakEngine engine, string webUrl)
        {
            EngineSnapshot snap = engine.GetSnapshot();
            List<DayRecord> recent = engine.Stats.GetRecentDays(7, DateTime.Now);
            List<ActivityLogEntry> logs = engine.GetRecentLogs();
            HealthTip tip = engine.CurrentTip;

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["state"] = snap.State.ToString();
            payload["statusMessage"] = snap.StatusMessage;
            payload["workElapsedSeconds"] = snap.WorkElapsedSeconds;
            payload["workTotalSeconds"] = snap.WorkTotalSeconds;
            payload["workRemainingSeconds"] = snap.WorkRemainingSeconds;
            payload["snoozeRemainingSeconds"] = snap.SnoozeRemainingSeconds;
            payload["snoozeTotalSeconds"] = snap.SnoozeTotalSeconds;
            payload["restRemainingSeconds"] = snap.RestRemainingSeconds;
            payload["restTotalSeconds"] = snap.RestTotalSeconds;
            payload["dndRemainingSeconds"] = snap.DndRemainingSeconds;
            payload["currentIdleSeconds"] = Math.Round(snap.CurrentIdleSeconds, 1);
            payload["progressRatio"] = Math.Round(snap.ProgressRatio, 4);
            payload["webUrl"] = webUrl;
            payload["configPath"] = AppSettings.GetConfigPath();
            payload["serverTime"] = DateTime.Now.ToString("HH:mm:ss");

            if (snap.TodayStats != null)
            {
                Dictionary<string, object> td = new Dictionary<string, object>();
                td["dateKey"] = snap.TodayStats.DateKey;
                td["completedBreaks"] = snap.TodayStats.CompletedBreaks;
                td["skippedBreaks"] = snap.TodayStats.SkippedBreaks;
                td["snoozeCount"] = snap.TodayStats.SnoozeCount;
                td["activeWorkSeconds"] = snap.TodayStats.ActiveWorkSeconds;
                td["totalRestSeconds"] = snap.TodayStats.TotalRestSeconds;
                payload["today"] = td;
            }

            List<Dictionary<string, object>> daysList = new List<Dictionary<string, object>>();
            for (int i = 0; i < recent.Count; i++)
            {
                DayRecord d = recent[i];
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["dateKey"] = d.DateKey;
                item["completedBreaks"] = d.CompletedBreaks;
                item["skippedBreaks"] = d.SkippedBreaks;
                item["snoozeCount"] = d.SnoozeCount;
                item["activeWorkSeconds"] = d.ActiveWorkSeconds;
                item["totalRestSeconds"] = d.TotalRestSeconds;
                daysList.Add(item);
            }
            payload["recentDays"] = daysList;

            if (tip != null)
            {
                Dictionary<string, object> tipObj = new Dictionary<string, object>();
                tipObj["category"] = tip.Category;
                tipObj["title"] = tip.Title;
                tipObj["detail"] = tip.Detail;
                tipObj["categoryEn"] = tip.CategoryEn;
                tipObj["titleEn"] = tip.TitleEn;
                tipObj["detailEn"] = tip.DetailEn;
                payload["currentTip"] = tipObj;
            }

            AppSettings st = engine.Settings;
            Dictionary<string, object> stObj = new Dictionary<string, object>();
            stObj["workMinutes"] = st.WorkMinutes;
            stObj["breakMinutes"] = st.BreakMinutes;
            stObj["idlePauseMinutes"] = st.IdlePauseMinutes;
            stObj["idleResetMinutes"] = st.IdleResetMinutes;
            stObj["snoozeMinutes"] = st.SnoozeMinutes;
            stObj["soundEnabled"] = st.SoundEnabled;
            stObj["autoStart"] = st.AutoStart;
            stObj["autoResetOnLock"] = st.AutoResetOnLock;
            stObj["fullscreenDnd"] = st.FullscreenDnd;
            stObj["startMinimized"] = st.StartMinimized;
            stObj["themeMode"] = st.ThemeMode;
            stObj["language"] = st.Language;
            stObj["webPort"] = st.WebPort;
            payload["settings"] = stObj;

            List<Dictionary<string, object>> logList = new List<Dictionary<string, object>>();
            for (int i = logs.Count - 1; i >= 0; i--)
            {
                Dictionary<string, object> l = new Dictionary<string, object>();
                l["time"] = logs[i].Time;
                l["level"] = logs[i].Level;
                l["message"] = logs[i].Message;
                logList.Add(l);
            }
            payload["logs"] = logList;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(payload);
        }

        public static string SerializeAllTips()
        {
            HealthTip[] tips = TipsProvider.GetAllTips();
            List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
            for (int i = 0; i < tips.Length; i++)
            {
                Dictionary<string, object> item = new Dictionary<string, object>();
                item["category"] = tips[i].Category;
                item["title"] = tips[i].Title;
                item["detail"] = tips[i].Detail;
                item["categoryEn"] = tips[i].CategoryEn;
                item["titleEn"] = tips[i].TitleEn;
                item["detailEn"] = tips[i].DetailEn;
                list.Add(item);
            }
            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(list);
        }

        public void Dispose()
        {
            _running = false;
            if (_listener != null)
            {
                try { _listener.Stop(); } catch { }
                _listener = null;
            }
        }
    }
}
