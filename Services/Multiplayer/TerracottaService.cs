using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NodePulse.Services.Multiplayer
{
    public sealed class TerracottaService : IDisposable
    {
        private Process? _process;
        private HttpClient? _http;
        private int _port;
        private bool _disposed;
        private string? _handoffPath;

        private readonly StringBuilder _capturedOut = new();
        private readonly StringBuilder _capturedErr = new();
        private int? _exitCode;

        private TaskCompletionSource<int>? _portTcs;
        private bool _portParsed;

        private const string ExpectedVersion = "0.4.2";
        private static readonly TimeSpan HandoffTimeout = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

        public bool IsRunning => _process != null && !_process.HasExited;
        public int Port => _port;
        public string? Version { get; private set; }

        public event Action<TerracottaState>? StateChanged;

        private CancellationTokenSource? _pollCts;

        public async Task StartAsync(CancellationToken ct = default)
        {
            if (IsRunning) return;

            _capturedOut.Clear();
            _capturedErr.Clear();
            _exitCode = null;
            _portParsed = false;
            _portTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

            string? exePath = await TerracottaBinaryManager.EnsureExecutableAsync(null, ct);
            if (string.IsNullOrEmpty(exePath))
                throw new Exception("当前平台不支持陶瓦联机（安卓端请走 FFI 实现）");

            _handoffPath = Path.Combine(
                Path.GetTempPath(),
                $"nodepulse-terracotta-{Guid.NewGuid():N}.json");
            await File.WriteAllTextAsync(_handoffPath, "{}", ct);

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            string hmclFlag = OperatingSystem.IsWindows() ? "--hmcl2" : "--hmcl";
            psi.ArgumentList.Add(hmclFlag);
            psi.ArgumentList.Add(_handoffPath);

            try
            {
                psi.EnvironmentVariables["BROWSER"] = "none";
            }
            catch { }

            _process = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true
            };

            _process.OutputDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    Debug.WriteLine($"[Terracotta] {e.Data}");
                    _capturedOut.AppendLine(e.Data);
                    TryParsePort(e.Data);
                }
            };
            _process.ErrorDataReceived += (s, e) =>
            {
                if (e.Data != null)
                {
                    Debug.WriteLine($"[Terracotta] {e.Data}");
                    _capturedErr.AppendLine(e.Data);
                }
            };
            _process.Exited += (s, e) => _exitCode = _process?.ExitCode;

            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();

            try
            {
                _port = await WaitForHandoffAsync(_process, _handoffPath, ct);
            }
            catch
            {
                Stop();
                throw;
            }

            _http = new HttpClient
            {
                BaseAddress = new Uri($"http://127.0.0.1:{_port}/"),
                Timeout = RequestTimeout
            };

            var meta = await GetMetaAsync(ct);
            if (meta != null)
            {
                Version = meta.Version;
                Debug.WriteLine(
                    $"[Terracotta] 版本={meta.Version} OS={meta.TargetOs} Arch={meta.TargetArch}");

                if (!string.Equals(meta.TargetOs, "windows", StringComparison.OrdinalIgnoreCase)
                    && OperatingSystem.IsWindows())
                {
                    Debug.WriteLine(
                        $"[Terracotta] 警告：meta 报告的 OS 与当前平台不一致");
                }
            }

            _pollCts = new CancellationTokenSource();
            _ = PollStateLoopAsync(_pollCts.Token);
        }

        private async Task<int> WaitForHandoffAsync(
            Process process, string handoffPath, CancellationToken ct)
        {
#pragma warning disable CS4014
            _ = PollHandoffFileAsync(handoffPath);
#pragma warning restore CS4014

            try
            {
                var port = await _portTcs!.Task.WaitAsync(HandoffTimeout, ct);
                return port;
            }
            catch (TimeoutException)
            {
                if (process.HasExited)
                {
                    int code = process.ExitCode;
                    var err = _capturedErr.ToString().Trim();
                    var outp = _capturedOut.ToString().Trim();
                    var detail = new List<string>
                    {
                        $"退出码：{code}"
                    };
                    if (!string.IsNullOrEmpty(err))
                        detail.Add($"错误输出：{err}");
                    if (!string.IsNullOrEmpty(outp))
                        detail.Add($"标准输出：{outp}");
                    if (string.IsNullOrEmpty(err) && string.IsNullOrEmpty(outp))
                        detail.Add("（进程无任何输出）");

                    throw new Exception(
                        "陶瓦联机启动失败（进程提前退出）\n\n" +
                        string.Join("\n", detail) + "\n\n" +
                        "可能原因：\n" +
                        "· 已有残留的 terracotta 进程在运行（全局互斥锁被占用）\n" +
                        "· Linux 下缺少动态库依赖（如 libX11、libxcb、libgcc 等）\n" +
                        "· 已下载的 terracotta 与当前系统不兼容\n" +
                        "请关闭旧的 terracotta 进程后重试，并根据上方输出定位原因");
                }

                throw new TimeoutException("启动陶瓦联机超时（20 秒内未收到端口）");
            }
        }

        private async Task PollHandoffFileAsync(string handoffPath)
        {
            try
            {
                while (!_portParsed)
                {
                    try
                    {
                        var text = await File.ReadAllTextAsync(handoffPath);
                        using var doc = System.Text.Json.JsonDocument.Parse(text);
                        if (doc.RootElement.TryGetProperty("port", out var p)
                            && p.TryGetInt32(out int port)
                            && port > 0 && port <= 65535
                            && !_portParsed)
                        {
                            _portParsed = true;
                            _portTcs?.TrySetResult(port);
                            return;
                        }
                    }
                    catch (IOException) { }
                    catch (System.Text.Json.JsonException) { }

                    await Task.Delay(80);
                }
            }
            catch {  }
        }

        private void TryParsePort(string line)
        {
            if (_portParsed || _portTcs == null || string.IsNullOrWhiteSpace(line))
                return;

            var url = System.Text.RegularExpressions.Regex.Match(
                line, @"http://127\.0\.0\.1:(\d+)");
            if (url.Success)
            {
                if (int.TryParse(url.Groups[1].Value, out int p) && p > 0 && p <= 65535)
                {
                    _portParsed = true;
                    _portTcs.TrySetResult(p);
                }
                return;
            }

            if (line.IndexOf("secondary mode", StringComparison.OrdinalIgnoreCase) < 0)
                return;

            int idx = line.LastIndexOf("port=", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return;

            var digits = new string(
                line.Substring(idx + 5)
                    .TakeWhile(char.IsDigit)
                    .ToArray());

            if (int.TryParse(digits, out int port) && port > 0 && port <= 65535)
            {
                _portParsed = true;
                _portTcs.TrySetResult(port);
            }
        }

        public void Stop()
        {
            _pollCts?.Cancel();

            if (_process != null && !_process.HasExited && _http != null)
            {
                try
                {
                    _http.GetStringAsync("state/ide").Wait(TimeSpan.FromSeconds(2));
                }
                catch { }

                try
                {
                    _http.GetStringAsync("panic?peaceful=true").Wait(TimeSpan.FromSeconds(2));
                }
                catch { }

                try
                {
                    _process.WaitForExit(3000);
                }
                catch { }
            }

            try
            {
                if (_process != null && !_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(2000);
                }
            }
            catch { }

            _process?.Dispose();
            _process = null;
            _http?.Dispose();
            _http = null;
            _port = 0;

            CleanupHandoffFile();
        }

        private void CleanupHandoffFile()
        {
            if (string.IsNullOrEmpty(_handoffPath)) return;
            try { if (File.Exists(_handoffPath)) File.Delete(_handoffPath); }
            catch { }
            _handoffPath = null;
        }

        public async Task<TerracottaMeta?> GetMetaAsync(CancellationToken ct = default)
        {
            EnsureHttp();
            try
            {
                var json = await _http!.GetStringAsync("meta", ct);
                return JsonSerializer.Deserialize<TerracottaMeta>(json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Terracotta] GetMeta 失败: {ex.Message}");
                return null;
            }
        }

        public async Task<TerracottaState?> GetStateAsync(CancellationToken ct = default)
        {
            EnsureHttp();
            try
            {
                var json = await _http!.GetStringAsync("state", ct);
                return JsonSerializer.Deserialize<TerracottaState>(json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Terracotta] GetState 失败: {ex.Message}");
                return null;
            }
        }

        public async Task SetWaitingAsync(CancellationToken ct = default)
        {
            EnsureHttp();
            await _http!.GetStringAsync("state/ide", ct);
        }

        public async Task SetScanningAsync(
            string? player = null,
            CancellationToken ct = default)
        {
            EnsureHttp();
            var url = "state/scanning";
            if (!string.IsNullOrEmpty(player))
                url += $"?player={Uri.EscapeDataString(player)}";

            await _http!.GetStringAsync(url, ct);
        }

        public async Task SetGuestingAsync(
            string room,
            string? player = null,
            CancellationToken ct = default)
        {
            EnsureHttp();
            var url = $"state/guesting?room={Uri.EscapeDataString(room)}";
            if (!string.IsNullOrEmpty(player))
                url += $"&player={Uri.EscapeDataString(player)}";

            await _http!.GetStringAsync(url, ct);
        }

        private async Task PollStateLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var state = await GetStateAsync(ct);
                    if (state != null)
                        StateChanged?.Invoke(state);
                }
                catch { }

                try { await Task.Delay(1000, ct); }
                catch (OperationCanceledException) { break; }
            }
        }

        private void EnsureHttp()
        {
            if (_http == null)
                throw new InvalidOperationException(
                    "Terracotta 尚未启动，请先调用 StartAsync()");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}