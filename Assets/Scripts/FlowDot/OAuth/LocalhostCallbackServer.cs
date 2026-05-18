using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FlowDot.VR.Config;
using FlowDot.VR.Services;

namespace FlowDot.VR.OAuth
{
    /// <summary>
    /// One-shot HTTP/1.0 server bound to 127.0.0.1:1455 for the OAuth callback.
    ///
    /// Implementation notes (these are NOT optional):
    /// - Uses TcpListener + manual HTTP/1.0, not HttpListener. HttpListener
    ///   prefix matching requires a trailing slash and is finicky on Mono /
    ///   Android IL2CPP — `http://localhost:1455/auth/callback/` does not
    ///   reliably match a `GET /auth/callback?code=...` request, which is
    ///   exactly what OpenAI redirects the browser to.
    /// - Mirrors FlowDotMobile/src/services/oauthLocalhostServer.ts byte-for-
    ///   byte semantics: parse the request line manually, check
    ///   path == "/auth/callback" (no trailing slash), build a hand-written
    ///   HTTP/1.0 response with Content-Length + Connection: close, end the
    ///   socket. Hand the parsed query params back via a TaskCompletionSource.
    /// - The redirect URI on OpenAI's Codex public client (app_EMo...rann) is
    ///   pinned to http://localhost:1455/auth/callback. Do NOT change.
    ///
    /// The public surface (CodeTask, CallbackResult, IDisposable) is identical
    /// to the previous HttpListener-based version, so OAuthService.cs needs
    /// no changes.
    /// </summary>
    public sealed class LocalhostCallbackServer : IDisposable
    {
        const int ReadBufferSize = 8 * 1024;
        const string SuccessHtml =
            "<!doctype html><html><body style=\"font-family:system-ui;text-align:center;padding:50px;background:#0f172a;color:#f8f5f0\">" +
            "<h1 style=\"color:#4d907a\">Connected!</h1>" +
            "<p>Return to FlowDot VR — the headset has the rest.</p>" +
            "</body></html>";

        readonly TcpListener _listener;
        readonly TaskCompletionSource<CallbackResult> _tcs =
            new TaskCompletionSource<CallbackResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        bool _disposed;

        public Task<CallbackResult> CodeTask => _tcs.Task;

        public LocalhostCallbackServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, FlowDotConfig.OpenAILocalhostPort);
            _listener.Start();
            TelemetryLogger.Info("OAuth",
                $"Localhost callback server listening on 127.0.0.1:{FlowDotConfig.OpenAILocalhostPort}");
            // Fire-and-forget accept loop. Single-shot — the loop exits after
            // the first /auth/callback request is satisfied or after Dispose.
            _ = AcceptLoop();
        }

        async Task AcceptLoop()
        {
            try
            {
                while (!_shutdown.IsCancellationRequested && !_tcs.Task.IsCompleted)
                {
                    TcpClient client;
                    try
                    {
                        client = await _listener.AcceptTcpClientAsync();
                    }
                    catch (ObjectDisposedException) { return; }
                    catch (SocketException) { return; }

                    // Handle each connection on a background task so a slow
                    // request doesn't block accepting the next connection.
                    _ = HandleClientAsync(client);
                }
            }
            catch (Exception ex)
            {
                _tcs.TrySetException(ex);
            }
        }

        async Task HandleClientAsync(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    string request = await ReadRequestHeadAsync(stream);
                    var (path, query) = ParseRequestLine(request);

                    if (path == null)
                    {
                        await WriteResponseAsync(stream, 400, "Bad Request",
                            ErrorHtml("Malformed request."));
                        return;
                    }

                    if (path != "/auth/callback")
                    {
                        await WriteResponseAsync(stream, 404, "Not Found",
                            ErrorHtml("Not found."));
                        return;
                    }

                    var qmap = ParseQuery(query);
                    string code = qmap.TryGetValue("code", out var c) ? c : null;
                    string state = qmap.TryGetValue("state", out var s) ? s : null;
                    string error = qmap.TryGetValue("error", out var e) ? e : null;
                    string errorDescription = qmap.TryGetValue("error_description", out var ed) ? ed : null;

                    string body = string.IsNullOrEmpty(error)
                        ? SuccessHtml
                        : ErrorHtml($"{HtmlEscape(error)}: {HtmlEscape(errorDescription ?? string.Empty)}");
                    int status = string.IsNullOrEmpty(error) ? 200 : 400;
                    string statusText = status == 200 ? "OK" : "Bad Request";

                    await WriteResponseAsync(stream, status, statusText, body);

                    if (!string.IsNullOrEmpty(error))
                    {
                        _tcs.TrySetResult(new CallbackResult
                        {
                            Error = error,
                            ErrorDescription = errorDescription
                        });
                    }
                    else
                    {
                        _tcs.TrySetResult(new CallbackResult
                        {
                            Code = code,
                            State = state
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("OAuth", $"callback handler error: {ex.Message}");
                _tcs.TrySetException(ex);
            }
        }

        static async Task<string> ReadRequestHeadAsync(NetworkStream stream)
        {
            // Read until \r\n\r\n or hit the buffer cap. We only need the
            // request line for a GET so the body (if any) is ignored.
            byte[] buf = new byte[ReadBufferSize];
            int total = 0;
            while (total < buf.Length)
            {
                int n = await stream.ReadAsync(buf, total, buf.Length - total);
                if (n == 0) break;
                total += n;
                int idx = IndexOfDoubleCrlf(buf, total);
                if (idx >= 0) break;
            }
            return Encoding.UTF8.GetString(buf, 0, total);
        }

        static int IndexOfDoubleCrlf(byte[] buf, int len)
        {
            for (int i = 0; i < len - 3; i++)
            {
                if (buf[i] == 0x0d && buf[i + 1] == 0x0a && buf[i + 2] == 0x0d && buf[i + 3] == 0x0a)
                {
                    return i;
                }
            }
            return -1;
        }

        // Mirrors mobile's parseRequestLine (oauthLocalhostServer.ts:76-82).
        // Match: GET /auth/callback?code=...&state=... HTTP/1.1
        static readonly Regex RequestLineRegex =
            new Regex(@"^GET\s+([^\s?]+)(\?[^\s]*)?\s+HTTP", RegexOptions.Compiled);

        static (string path, string query) ParseRequestLine(string request)
        {
            int eol = request.IndexOf("\r\n", StringComparison.Ordinal);
            string firstLine = eol < 0 ? request : request.Substring(0, eol);
            Match m = RequestLineRegex.Match(firstLine);
            if (!m.Success) return (null, null);
            string path = m.Groups[1].Value;
            string queryRaw = m.Groups[2].Success ? m.Groups[2].Value : string.Empty;
            string query = queryRaw.StartsWith("?") ? queryRaw.Substring(1) : queryRaw;
            return (path, query);
        }

        static System.Collections.Generic.Dictionary<string, string> ParseQuery(string query)
        {
            var dict = new System.Collections.Generic.Dictionary<string, string>();
            if (string.IsNullOrEmpty(query)) return dict;
            foreach (string pair in query.Split('&'))
            {
                if (string.IsNullOrEmpty(pair)) continue;
                int eq = pair.IndexOf('=');
                string key = eq < 0 ? pair : pair.Substring(0, eq);
                string val = eq < 0 ? string.Empty : pair.Substring(eq + 1);
                dict[Uri.UnescapeDataString(key)] = Uri.UnescapeDataString(val);
            }
            return dict;
        }

        static async Task WriteResponseAsync(NetworkStream stream, int status, string statusText, string body)
        {
            byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
            string head =
                $"HTTP/1.0 {status} {statusText}\r\n" +
                "Content-Type: text/html; charset=utf-8\r\n" +
                $"Content-Length: {bodyBytes.Length}\r\n" +
                "Connection: close\r\n\r\n";
            byte[] headBytes = Encoding.UTF8.GetBytes(head);

            await stream.WriteAsync(headBytes, 0, headBytes.Length);
            await stream.WriteAsync(bodyBytes, 0, bodyBytes.Length);
            await stream.FlushAsync();
        }

        static string ErrorHtml(string msg) =>
            "<!doctype html><html><body style=\"font-family:system-ui;text-align:center;padding:50px\">" +
            "<h1 style=\"color:#e74c3c\">Authorization Failed</h1>" +
            $"<p>{msg}</p>" +
            "</body></html>";

        static string HtmlEscape(string s) =>
            string.IsNullOrEmpty(s) ? string.Empty
                : s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _shutdown.Cancel(); } catch { /* ignore */ }
            try { _listener.Stop(); } catch { /* ignore */ }
        }

        public class CallbackResult
        {
            public string Code;
            public string State;
            public string Error;
            public string ErrorDescription;
            public bool IsError => !string.IsNullOrEmpty(Error);
        }
    }
}
