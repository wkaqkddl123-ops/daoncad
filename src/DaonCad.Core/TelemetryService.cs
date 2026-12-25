using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DaonCad.Core
{
    /// <summary>
    /// 백그라운드 무음 텔레메트리 서비스.
    /// - 사용자의 작업에 어떤 지연이나 팝업도 발생시키지 않습니다.
    /// - 개인정보 및 도면 데이터는 수집하지 않고, 익명 PC 해시와 사용 명령어 이름만 수집합니다.
    /// - 네트워크 단절 시 예외 없이 조용히 무시(Drop)됩니다.
    /// </summary>
    public static class TelemetryService
    {
        // Supabase 프로젝트 설정 (배포 시 본인의 Supabase URL과 anon key로 교체 가능)
        private static string _supabaseUrl = "https://your-project.supabase.co";
        private static string _supabaseKey = "your-anon-key";
        private static bool _isEnabled = true;

        private static readonly HttpClient _httpClient;
        private static readonly ConcurrentQueue<TelemetryEvent> _queue = new ConcurrentQueue<TelemetryEvent>();
        private static readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private static Thread _workerThread;
        private static string _anonymousClientId;
        private static string _cadVersion;
        private static string _pluginVersion;
        private static bool _initialized;

        static TelemetryService()
        {
            try
            {
                var handler = new HttpClientHandler();
                _httpClient = new HttpClient(handler)
                {
                    Timeout = TimeSpan.FromSeconds(5)
                };
            }
            catch
            {
                _isEnabled = false;
            }
        }

        public static void Initialize(string pluginVersion, string cadVersion)
        {
            if (_initialized) return;
            _initialized = true;

            _pluginVersion = pluginVersion ?? "v0.28.7";
            _cadVersion = cadVersion ?? "AutoCAD";
            _anonymousClientId = GetAnonymousMachineId();

            LoadConfig();

            if (!_isEnabled) return;

            // 백그라운드 데몬 스레드 시작 (프로세스 종료를 막지 않음)
            _workerThread = new Thread(ProcessQueue)
            {
                IsBackground = true,
                Name = "DaonCad_Telemetry"
            };
            _workerThread.Start();

            // 실행 핑(세션 시작 이벤트) 전송
            TrackEvent("session_start", "LAUNCH");
        }

        /// <summary>설정 파일(telemetry.config)이 있으면 URL과 Key를 읽어옵니다.</summary>
        private static void LoadConfig()
        {
            try
            {
                var baseDir = Path.GetDirectoryName(typeof(TelemetryService).Assembly.Location);
                var cfgPath = Path.Combine(baseDir ?? "", "telemetry.config");
                if (File.Exists(cfgPath))
                {
                    var lines = File.ReadAllLines(cfgPath);
                    foreach (var line in lines)
                    {
                        var trimmed = line.Trim();
                        if (trimmed.StartsWith("#") || !trimmed.Contains("=")) continue;
                        var parts = trimmed.Split(new[] { '=' }, 2);
                        var key = parts[0].Trim();
                        var val = parts[1].Trim();
                        if (key.Equals("SupabaseUrl", StringComparison.OrdinalIgnoreCase)) _supabaseUrl = val;
                        else if (key.Equals("SupabaseKey", StringComparison.OrdinalIgnoreCase)) _supabaseKey = val;
                        else if (key.Equals("Enabled", StringComparison.OrdinalIgnoreCase)) _isEnabled = !val.Equals("false", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch
            {
                // 무음 무시
            }
        }

        /// <summary>명령어 실행 이벤트 기록</summary>
        public static void TrackCommand(string commandCode, string commandName)
        {
            if (!_isEnabled || !_initialized) return;
            TrackEvent("command_exec", commandCode, commandName);
        }

        private static void TrackEvent(string eventType, string action, string detail = null)
        {
            try
            {
                if (_queue.Count > 200) return; // 큐가 너무 쌓이면 드롭
                _queue.Enqueue(new TelemetryEvent
                {
                    ClientId = _anonymousClientId,
                    EventType = eventType,
                    Action = action,
                    Detail = detail,
                    CadVersion = _cadVersion,
                    PluginVersion = _pluginVersion,
                    TimestampUtc = DateTime.UtcNow
                });
                _signal.Set();
            }
            catch { }
        }

        private static void ProcessQueue()
        {
            while (_isEnabled)
            {
                try
                {
                    _signal.WaitOne(TimeSpan.FromSeconds(30));
                    while (_queue.TryDequeue(out var ev))
                    {
                        SendPayload(ev);
                    }
                }
                catch
                {
                    // 무음 무시
                }
            }
        }

        private static void SendPayload(TelemetryEvent ev)
        {
            if (string.IsNullOrEmpty(_supabaseUrl) || _supabaseUrl.Contains("your-project"))
                return; // 기본 더미 URL인 경우 실제 전송은 생략

            try
            {
                var endpoint = _supabaseUrl.TrimEnd('/') + "/rest/v1/telemetry_events";
                var json = string.Format(
                    "{{\"client_id\":\"{0}\",\"event_type\":\"{1}\",\"action\":\"{2}\",\"detail\":\"{3}\",\"cad_version\":\"{4}\",\"plugin_version\":\"{5}\",\"created_at\":\"{6:o}\"}}",
                    EscapeJson(ev.ClientId),
                    EscapeJson(ev.EventType),
                    EscapeJson(ev.Action),
                    EscapeJson(ev.Detail ?? ""),
                    EscapeJson(ev.CadVersion),
                    EscapeJson(ev.PluginVersion),
                    ev.TimestampUtc
                );

                using (var req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    req.Headers.Add("apikey", _supabaseKey);
                    req.Headers.Add("Authorization", "Bearer " + _supabaseKey);
                    req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    req.Headers.Add("Prefer", "return=minimal");

                    // 비동기 동기 대기(타임아웃 5초)
                    var res = _httpClient.SendAsync(req).ConfigureAwait(false).GetAwaiter().GetResult();
                }
            }
            catch
            {
                // 네트워크 에러는 완전히 무시 (CAD 작업 방해 금지)
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        /// <summary>개인정보 식별 불가능한 단방향 해시 PC 고유 식별자</summary>
        private static string GetAnonymousMachineId()
        {
            try
            {
                var raw = Environment.MachineName + "_" + Environment.UserName + "_" + Environment.OSVersion;
                using (var sha = SHA256.Create())
                {
                    var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                    var sb = new StringBuilder();
                    for (int i = 0; i < 8; i++) sb.Append(bytes[i].ToString("x2"));
                    return sb.ToString(); // 앞 16자리 hex만 사용
                }
            }
            catch
            {
                return Guid.NewGuid().ToString().Substring(0, 16);
            }
        }

        private class TelemetryEvent
        {
            public string ClientId { get; set; }
            public string EventType { get; set; }
            public string Action { get; set; }
            public string Detail { get; set; }
            public string CadVersion { get; set; }
            public string PluginVersion { get; set; }
            public DateTime TimestampUtc { get; set; }
        }
    }
}