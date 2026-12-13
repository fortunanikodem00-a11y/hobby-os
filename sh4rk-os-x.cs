using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SharkOSX.PullPit
{
    public sealed class LocalConfigModel
    {
        public string TursoUrl { get; set; } = "https//hobby-os-hobbyos.aws-eu-central-1.turso.io";
        public string TursoAuthToken { get; set; } = "eyJhbGciOiJFZERTQSIsInR5cCI6IkpXVCJ9.eyJhIjoicnciLCJpYXQiOjE3OTcxNzM2NTksImlkIjoiMDFhMjZmZTMtOGYwMS03MGNjLThhZDYtMjBlY2QyNmFjN2JkIiwia2lkIjoiYWgzV1pTcWEyRXFpZXoyVnVtWDBWN3VneGtqSWN3dFNLa0twMHE4TkFUYyIsInJpZCI6IjI2YjQzMDg0LTI0ZDctNGVjMS1hMWJlLTIyMGI4NjllNzNlMCJ9.jrCqHIvgxcQHvDdyhtlgSgF5vYayxqS_gNfuPmXmVjDaiWPhnXyKDYFoiTlUfTlC_FyeIxX3PiDNE51vnMh-Dg";
        public string GeminiApiKey { get; set; } = string.Empty;
        public bool IsMuted { get; set; } = false;
    }

    public sealed class DesktopAppItem
    {
        public string SourcePath { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public bool IsPackage { get; set; }
        public string AuthorKey { get; set; } = string.Empty;
        public string TrustedAuthorName { get; set; } = string.Empty;
        public bool IsTrusted => !string.IsNullOrWhiteSpace(TrustedAuthorName);
        public Image? CustomIcon { get; set; }
        public Rectangle Bounds { get; set; }
    }

    public sealed class EmbeddedWindowSession
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title { get; set; } = string.Empty;
        public Process Process { get; set; } = null!;
        public IntPtr ChildHwnd { get; set; }
        public Panel FramePanel { get; set; } = null!;
        public Panel HostArea { get; set; } = null!;
        public Button TaskbarButton { get; set; } = null!;
    }

    public sealed class SharkOSXForm : Form
    {
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };

        private readonly string _baseDir;
        private readonly string _srcRepoPath;
        private readonly string _localCfgPath;
        private LocalConfigModel _cfg = new();
        private Dictionary<string, string> _trustedKeysCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly List<DesktopAppItem> _items = new();
        private readonly List<EmbeddedWindowSession> _runningApps = new();

        private readonly Timer _clockTimer = new();
        private readonly Label _topClockLabel = new();
        private readonly Label _taskClockLabel = new();
        private readonly Panel _topBar = new();
        private readonly Panel _taskbar = new();
        private readonly FlowLayoutPanel _runningAppsFlow = new();
        private readonly Panel _startMenu = new();
        private readonly Button _btnMute = new();

        private int _scrollOffsetY = 0;
        private DesktopAppItem? _draggingItem = null;
        private Point _dragOffset = Point.Empty;
        private Point _mouseDownLocation = Point.Empty;
        private bool _isDragging = false;

        // Kolorystyka SHARK OS X
        private readonly Color _bgTop = Color.FromArgb(236, 239, 244);
        private readonly Color _bgBottom = Color.FromArgb(216, 222, 233);
        private readonly Color _cardFill = Color.FromArgb(245, 255, 255, 255);
        private readonly Color _cardBorder = Color.FromArgb(160, 203, 213, 224);
        private readonly Color _inkPrimary = Color.FromArgb(30, 41, 59);
        private readonly Color _inkMuted = Color.FromArgb(100, 116, 139);
        private readonly Color _accentBlue = Color.FromArgb(37, 99, 235);
        private readonly Color _trustGreen = Color.FromArgb(22, 163, 74);
        private readonly Color _warnAmber = Color.FromArgb(217, 119, 6);

        private const byte VK_VOLUME_MUTE = 0xAD;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_CHILD = 0x40000000;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_FRAMECHANGED = 0x0020;

        public SharkOSXForm()
        {
            Text = "SHARK OS X // Pull-Pit (0 + 1 × 2 · Okna Wewnętrzne · Taskbar · .pllp · TursoDB · Gemini)";
            Size = new Size(1280, 820);
            MinimumSize = new Size(980, 620);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _srcRepoPath = Path.Combine(_baseDir, "src_repo");
            _localCfgPath = Path.Combine(_baseDir, "sharkosx_cfg.json");
            Directory.CreateDirectory(_srcRepoPath);

            LoadLocalConfig();
            BuildChrome();
            BuildStartMenu();
            UpdateMuteButtonAppearance();
            ScanRepoAndLayoutItems();

            _clockTimer.Interval = 1000;
            _clockTimer.Tick += (_, _) => UpdateClock();
            _clockTimer.Start();
            UpdateClock();

            Shown += async (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(_cfg.TursoUrl) && !string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
                {
                    await RefreshTrustedKeysFromTursoAsync(showErrors: false);
                    ScanRepoAndLayoutItems();
                }
            };

            FormClosing += (_, _) =>
            {
                foreach (var session in _runningApps.ToList())
                {
                    try
                    {
                        if (!session.Process.HasExited)
                            session.Process.Kill(entireProcessTree: true);
                    }
                    catch { }
                }
            };
        }

        private void LoadLocalConfig()
        {
            try
            {
                if (File.Exists(_localCfgPath))
                {
                    string json = File.ReadAllText(_localCfgPath, Encoding.UTF8);
                    _cfg = JsonSerializer.Deserialize<LocalConfigModel>(json) ?? new LocalConfigModel();
                }
            }
            catch
            {
                _cfg = new LocalConfigModel();
            }
        }

        private void SaveLocalConfig()
        {
            var opts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(_localCfgPath, JsonSerializer.Serialize(_cfg, opts), Encoding.UTF8);
        }

        // ================= WYCISZANIE DŹWIĘKU SYSTEMOWEGO =================
        private void ToggleSystemMute()
        {
            keybd_event(VK_VOLUME_MUTE, 0, KEYEVENTF_EXTENDEDKEY, 0);
            keybd_event(VK_VOLUME_MUTE, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, 0);
            _cfg.IsMuted = !_cfg.IsMuted;
            SaveLocalConfig();
            UpdateMuteButtonAppearance();
        }

        private void UpdateMuteButtonAppearance()
        {
            if (_cfg.IsMuted)
            {
                _btnMute.Text = "🔇 MUTE";
                _btnMute.BackColor = Color.FromArgb(254, 226, 226);
                _btnMute.ForeColor = Color.FromArgb(185, 28, 28);
            }
            else
            {
                _btnMute.Text = "🔊 AUDIO";
                _btnMute.BackColor = Color.White;
                _btnMute.ForeColor = _inkPrimary;
            }
        }

        // ================= TURSO LIBSQL HTTP PIPELINE =================
        private string GetTursoPipelineEndpoint()
        {
            string baseUrl = _cfg.TursoUrl.Trim().TrimEnd('/');
            if (!baseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                baseUrl = "https://" + baseUrl;
            }
            return baseUrl + "/v2/pipeline";
        }

        private async Task<JsonDocument> ExecuteTursoPipelineAsync(params object[] requests)
        {
            if (string.IsNullOrWhiteSpace(_cfg.TursoUrl) || string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
                throw new InvalidOperationException("Uzupełnij Turso Database URL oraz Turso Auth Token w oknie 'Turso Twórcy'.");

            var payload = new { requests };
            string jsonBody = JsonSerializer.Serialize(payload);

            using var req = new HttpRequestMessage(HttpMethod.Post, GetTursoPipelineEndpoint());
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.TursoAuthToken.Trim());
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            using var resp = await _http.SendAsync(req);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                throw new Exception($"Turso HTTP {(int)resp.StatusCode}: {respText}");

            return JsonDocument.Parse(respText);
        }

        private async Task EnsureTursoTableAsync()
        {
            var createReq = new
            {
                type = "execute",
                stmt = new
                {
                    sql = "CREATE TABLE IF NOT EXISTS trusted_authors (sign_key TEXT PRIMARY KEY, author_name TEXT NOT NULL)"
                }
            };
            using var doc = await ExecuteTursoPipelineAsync(createReq);
        }

        private async Task RefreshTrustedKeysFromTursoAsync(bool showErrors = true)
        {
            try
            {
                await EnsureTursoTableAsync();

                var selectReq = new
                {
                    type = "execute",
                    stmt = new
                    {
                        sql = "SELECT sign_key, author_name FROM trusted_authors ORDER BY author_name ASC"
                    }
                };

                using var doc = await ExecuteTursoPipelineAsync(selectReq);
                var updated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                var results = doc.RootElement.GetProperty("results");
                if (results.GetArrayLength() > 0)
                {
                    var res0 = results[0];
                    if (res0.TryGetProperty("response", out var responseObj) &&
                        responseObj.TryGetProperty("result", out var resultObj) &&
                        resultObj.TryGetProperty("rows", out var rowsObj))
                    {
                        foreach (var row in rowsObj.EnumerateArray())
                        {
                            if (row.GetArrayLength() >= 2)
                            {
                                string? keyVal = row[0].TryGetProperty("value", out var kVal) ? kVal.GetString() : null;
                                string? authorVal = row[1].TryGetProperty("value", out var aVal) ? aVal.GetString() : null;
                                if (!string.IsNullOrWhiteSpace(keyVal) && !string.IsNullOrWhiteSpace(authorVal))
                                {
                                    updated[keyVal.Trim()] = authorVal.Trim();
                                }
                            }
                        }
                    }
                }

                _trustedKeysCache = updated;
            }
            catch (Exception ex)
            {
                if (showErrors)
                {
                    MessageBox.Show($"Błąd połączenia z bazą Turso:\n{ex.Message}", "SHARK OS X // Turso Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private async Task UpsertTrustedAuthorTursoAsync(string signKey, string authorName)
        {
            await EnsureTursoTableAsync();

            var stmtReq = new
            {
                type = "execute",
                stmt = new
                {
                    sql = "INSERT INTO trusted_authors (sign_key, author_name) VALUES (?, ?) ON CONFLICT(sign_key) DO UPDATE SET author_name = excluded.author_name",
                    args = new[]
                    {
                        new { type = "text", value = signKey },
                        new { type = "text", value = authorName }
                    }
                }
            };

            using var doc = await ExecuteTursoPipelineAsync(stmtReq);
        }

        private async Task DeleteTrustedAuthorTursoAsync(string signKey)
        {
            await EnsureTursoTableAsync();

            var stmtReq = new
            {
                type = "execute",
                stmt = new
                {
                    sql = "DELETE FROM trusted_authors WHERE sign_key = ?",
                    args = new[]
                    {
                        new { type = "text", value = signKey }
                    }
                }
            };

            using var doc = await ExecuteTursoPipelineAsync(stmtReq);
        }

        // ================= GÓRNY PASEK, START I PASEK ZADAŃ =================
        private void BuildChrome()
        {
            _topBar.Dock = DockStyle.Top;
            _topBar.Height = 34;
            _topBar.BackColor = Color.FromArgb(248, 250, 252);
            _topBar.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(226, 232, 240), 1);
                e.Graphics.DrawLine(pen, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
            };

            var brandLabel = new Label
            {
                Text = "🦈  SHARK OS X  ·  Pull-Pit (0 + 1 × 2)  ·  Okna wewnątrz pulpitu  ·  TursoDB",
                AutoSize = true,
                Location = new Point(16, 8),
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };

            _topClockLabel.AutoSize = true;
            _topClockLabel.ForeColor = _inkPrimary;
            _topClockLabel.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            _topBar.Controls.Add(brandLabel);
            _topBar.Controls.Add(_topClockLabel);
            Controls.Add(_topBar);

            // Systemowy pasek zadań na dole
            _taskbar.Dock = DockStyle.Bottom;
            _taskbar.Height = 48;
            _taskbar.BackColor = Color.FromArgb(241, 245, 249);
            _taskbar.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(203, 213, 225), 1);
                e.Graphics.DrawLine(pen, 0, 0, _taskbar.Width, 0);
            };

            var btnStart = CreateTaskbarButton("🦈 Start", _accentBlue, Color.White, 92, 10, 8);
            btnStart.Click += (_, _) => ToggleStartMenu();

            var btnRefresh = CreateTaskbarButton("↻", Color.White, _inkPrimary, 38, 108, 8);
            btnRefresh.Click += async (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(_cfg.TursoUrl) && !string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
                    await RefreshTrustedKeysFromTursoAsync(showErrors: false);
                ScanRepoAndLayoutItems();
            };

            var btnGemini = CreateTaskbarButton("✨ AI", Color.FromArgb(219, 234, 254), _accentBlue, 68, 152, 8);
            btnGemini.Click += (_, _) => OpenGeminiAssistantDialog();

            // Pasek uruchomionych aplikacji wewnątrz pull-pitu (środek paska zadań)
            _runningAppsFlow.Location = new Point(230, 6);
            _runningAppsFlow.Size = new Size(760, 36);
            _runningAppsFlow.FlowDirection = FlowDirection.LeftToRight;
            _runningAppsFlow.WrapContents = false;
            _runningAppsFlow.AutoScroll = true;
            _runningAppsFlow.BackColor = Color.Transparent;

            _btnMute.Text = "🔊 AUDIO";
            _btnMute.FlatStyle = FlatStyle.Flat;
            _btnMute.FlatAppearance.BorderSize = 0;
            _btnMute.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _btnMute.Size = new Size(92, 32);
            _btnMute.Cursor = Cursors.Hand;
            _btnMute.Click += (_, _) => ToggleSystemMute();

            _taskClockLabel.AutoSize = true;
            _taskClockLabel.ForeColor = _inkPrimary;
            _taskClockLabel.Font = new Font("Segoe UI", 9f, FontStyle.Bold);

            _taskbar.Controls.AddRange(new Control[] { btnStart, btnRefresh, btnGemini, _runningAppsFlow, _btnMute, _taskClockLabel });
            Controls.Add(_taskbar);

            PositionBars();
        }

        private void BuildStartMenu()
        {
            _startMenu.Size = new Size(276, 304);
            _startMenu.BackColor = Color.FromArgb(248, 250, 252);
            _startMenu.Visible = false;
            _startMenu.Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, _startMenu.Width - 1, _startMenu.Height - 1);
                using var path = CreateRoundedRectangle(rect, 18);
                using var pen = new Pen(Color.FromArgb(148, 163, 184), 1.5f);
                e.Graphics.DrawPath(pen, path);
            };
            _startMenu.Resize += (_, _) =>
                _startMenu.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, _startMenu.Width, _startMenu.Height, 18, 18));

            var header = new Label
            {
                Text = "🦈 SHARK OS X  ·  MENU START",
                Location = new Point(16, 14),
                Size = new Size(244, 24),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = _accentBlue
            };

            var mAi = CreateStartMenuItem("✨ Gemini AI (+ zapis do .cs)", 46, _inkPrimary);
            mAi.Click += (_, _) => { _startMenu.Visible = false; OpenGeminiAssistantDialog(); };

            var mPkg = CreateStartMenuItem("📦 Kreator paczek .pllp / .pullpit", 86, _inkPrimary);
            mPkg.Click += (_, _) => { _startMenu.Visible = false; OpenPackageBuilderDialog(); };

            var mTurso = CreateStartMenuItem("🛡️ Baza twórców Turso", 126, _inkPrimary);
            mTurso.Click += (_, _) => { _startMenu.Visible = false; OpenTrustManagerDialog(); };

            var mRepo = CreateStartMenuItem("📂 Otwórz folder src_repo", 166, _inkPrimary);
            mRepo.Click += (_, _) => { _startMenu.Visible = false; Process.Start(new ProcessStartInfo { FileName = _srcRepoPath, UseShellExecute = true }); };

            var mMute = CreateStartMenuItem("🔇 / 🔊 Przełącz wyciszenie", 206, _inkPrimary);
            mMute.Click += (_, _) => { ToggleSystemMute(); };

            var mExit = CreateStartMenuItem("⏻ Zamknij SHARK OS X", 248, Color.FromArgb(185, 28, 28));
            mExit.Click += (_, _) => Close();

            _startMenu.Controls.AddRange(new Control[] { header, mAi, mPkg, mTurso, mRepo, mMute, mExit });
            Controls.Add(_startMenu);
            _startMenu.BringToFront();
        }

        private static Button CreateStartMenuItem(string text, int y, Color fore)
        {
            return new Button
            {
                Text = text,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 0 },
                BackColor = Color.White,
                ForeColor = fore,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Size = new Size(244, 34),
                Location = new Point(16, y),
                Cursor = Cursors.Hand
            };
        }

        private void ToggleStartMenu()
        {
            PositionBars();
            _startMenu.Visible = !_startMenu.Visible;
            if (_startMenu.Visible)
                _startMenu.BringToFront();
        }

        private static Button CreateTaskbarButton(string text, Color back, Color fore, int width, int x, int y)
        {
            return new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 0 },
                BackColor = back,
                ForeColor = fore,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Size = new Size(width, 32),
                Location = new Point(x, y),
                Cursor = Cursors.Hand
            };
        }

        private void PositionBars()
        {
            _topClockLabel.Location = new Point(Math.Max(460, ClientSize.Width - 185), 8);

            int rightAreaWidth = 195;
            int flowWidth = Math.Max(140, ClientSize.Width - 230 - rightAreaWidth);
            _runningAppsFlow.Size = new Size(flowWidth, 36);

            _btnMute.Location = new Point(ClientSize.Width - 185, 8);
            _taskClockLabel.Location = new Point(ClientSize.Width - 84, 15);

            _startMenu.Location = new Point(12, ClientSize.Height - _taskbar.Height - _startMenu.Height - 8);
        }

        private void UpdateClock()
        {
            _topClockLabel.Text = DateTime.Now.ToString("ddd d MMM  HH:mm:ss");
            _taskClockLabel.Text = DateTime.Now.ToString("HH:mm:ss");
        }

        // ================= SKANOWANIE SRC_REPO I PACZEK .PLLP / .PULLPIT =================
        public void ScanRepoAndLayoutItems()
        {
            foreach (var old in _items)
                old.CustomIcon?.Dispose();

            _items.Clear();
            _scrollOffsetY = 0;

            if (!Directory.Exists(_srcRepoPath))
            {
                Invalidate();
                return;
            }

            var supportedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cs", ".pllp", ".pullpit" };
            var files = Directory.GetFiles(_srcRepoPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => supportedExts.Contains(Path.GetExtension(f)))
                .OrderBy(f => f)
                .ToArray();

            const int startX = 48;
            const int startY = 62;
            const int cellW = 166;
            const int cellH = 152;
            const int iconW = 124;
            const int iconH = 118;

            int cols = Math.Max(1, (ClientSize.Width - startX * 2) / cellW);

            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string ext = Path.GetExtension(file);
                bool isPkg = ext.Equals(".pllp", StringComparison.OrdinalIgnoreCase) || ext.Equals(".pullpit", StringComparison.OrdinalIgnoreCase);

                var item = new DesktopAppItem
                {
                    SourcePath = file,
                    Title = Path.GetFileNameWithoutExtension(file),
                    IsPackage = isPkg,
                    Bounds = new Rectangle(startX + (i % cols) * cellW, startY + (i / cols) * cellH, iconW, iconH)
                };

                if (isPkg)
                {
                    InspectPackageMetadata(item);
                }

                _items.Add(item);
            }

            Invalidate();
        }

        private void InspectPackageMetadata(DesktopAppItem item)
        {
            try
            {
                using var archive = ZipFile.OpenRead(item.SourcePath);

                var keyEntry = archive.Entries.FirstOrDefault(e =>
                    e.Name.EndsWith(".keypullozetext", StringComparison.OrdinalIgnoreCase));

                if (keyEntry != null)
                {
                    using var sr = new StreamReader(keyEntry.Open(), Encoding.UTF8);
                    item.AuthorKey = sr.ReadToEnd().Trim();
                    if (_trustedKeysCache.TryGetValue(item.AuthorKey, out string? authorName))
                    {
                        item.TrustedAuthorName = authorName;
                    }
                }

                var iconEntry = archive.Entries.FirstOrDefault(e =>
                    (e.FullName.StartsWith("app/icon/", StringComparison.OrdinalIgnoreCase) ||
                     e.FullName.StartsWith("app\\icon\\", StringComparison.OrdinalIgnoreCase)) &&
                    e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

                if (iconEntry != null)
                {
                    using var stream = iconEntry.Open();
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    ms.Position = 0;
                    using var tmpImg = Image.FromStream(ms);
                    item.CustomIcon = new Bitmap(tmpImg);
                }
            }
            catch
            {
                // Niepełne lub uszkodzone archiwum
            }
        }

        // ================= PRZECIĄGANIE IKON I PRZEWIJANIE =================
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionBars();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.KeyCode == Keys.Escape && _startMenu.Visible)
            {
                _startMenu.Visible = false;
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Up)
            {
                _scrollOffsetY = Math.Min(0, _scrollOffsetY + 52);
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Down)
            {
                _scrollOffsetY = Math.Max(-GetMaxScrollOffset(), _scrollOffsetY - 52);
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F5)
            {
                ScanRepoAndLayoutItems();
                e.Handled = true;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta > 0)
                _scrollOffsetY = Math.Min(0, _scrollOffsetY + 52);
            else if (e.Delta < 0)
                _scrollOffsetY = Math.Max(-GetMaxScrollOffset(), _scrollOffsetY - 52);

            Invalidate();
        }

        private int GetMaxScrollOffset()
        {
            if (_items.Count == 0) return 0;
            int usableHeight = ClientSize.Height - _topBar.Height - _taskbar.Height;
            int bottomMost = _items.Max(i => i.Bounds.Bottom) + 32;
            return Math.Max(0, bottomMost - usableHeight);
        }

        private DesktopAppItem? HitTestItem(Point screenPt)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var r = _items[i].Bounds;
                r.Offset(0, _scrollOffsetY);
                if (r.Contains(screenPt))
                    return _items[i];
            }
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_startMenu.Visible && !_startMenu.Bounds.Contains(e.Location))
                _startMenu.Visible = false;

            if (e.Button != MouseButtons.Left) return;

            var hit = HitTestItem(e.Location);
            if (hit != null)
            {
                _draggingItem = hit;
                _mouseDownLocation = e.Location;
                _isDragging = false;

                var currentScreenBounds = hit.Bounds;
                currentScreenBounds.Offset(0, _scrollOffsetY);
                _dragOffset = new Point(e.X - currentScreenBounds.X, e.Y - currentScreenBounds.Y);

                _items.Remove(hit);
                _items.Add(hit);
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingItem == null || e.Button != MouseButtons.Left) return;

            if (!_isDragging && (Math.Abs(e.X - _mouseDownLocation.X) > 4 || Math.Abs(e.Y - _mouseDownLocation.Y) > 4))
                _isDragging = true;

            if (_isDragging)
            {
                int newX = e.X - _dragOffset.X;
                int newY = e.Y - _dragOffset.Y - _scrollOffsetY;
                _draggingItem.Bounds = new Rectangle(newX, newY, _draggingItem.Bounds.Width, _draggingItem.Bounds.Height);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _draggingItem = null;
            _isDragging = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;

            var hit = HitTestItem(e.Location);
            if (hit != null)
            {
                _ = LaunchAppInsidePullPitAsync(hit);
            }
        }

        // ================= URUCHAMIANIE I OSADZANIE OKNA WEWNĄTRZ PULL-PITU =================
        private async Task LaunchAppInsidePullPitAsync(DesktopAppItem item)
        {
            try
            {
                if (item.IsPackage && !item.IsTrusted)
                {
                    string keyInfo = string.IsNullOrWhiteSpace(item.AuthorKey)
                        ? "(brak pliku .keypullozetext)"
                        : item.AuthorKey;

                    var res = MessageBox.Show(
                        $"Paczka '{item.Title}' nie ma klucza uznanego za bezpieczny w bazie Turso!\n\n" +
                        $"Klucz podpisu: {keyInfo}\n\n" +
                        "Czy na pewno chcesz ją rozpakować i uruchomić?",
                        "SHARK OS X Gatekeeper // Ostrzeżenie bezpieczeństwa",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning
                    );

                    if (res != DialogResult.Yes) return;
                }

                string safeName = new string(item.Title.Where(char.IsLetterOrDigit).ToArray());
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "App";

                string buildRoot = Path.Combine(
                    Path.GetTempPath(),
                    "SharkOSX_PullPit_Run",
                    $"{safeName}_{Guid.NewGuid():N}"
                );
                Directory.CreateDirectory(buildRoot);

                string csprojPath = Path.Combine(buildRoot, $"{safeName}.csproj");
                string targetProgramCs = Path.Combine(buildRoot, "Program.cs");

                string csprojContent =
                    "<Project Sdk=\"Microsoft.NET.Sdk\">\n" +
                    "  <PropertyGroup>\n" +
                    "    <OutputType>WinExe</OutputType>\n" +
                    "    <TargetFramework>net10.0-windows</TargetFramework>\n" +
                    "    <UseWindowsForms>true</UseWindowsForms>\n" +
                    "    <ImplicitUsings>enable</ImplicitUsings>\n" +
                    "    <Nullable>enable</Nullable>\n" +
                    "  </PropertyGroup>\n" +
                    "</Project>\n";

                File.WriteAllText(csprojPath, csprojContent);

                if (!item.IsPackage)
                {
                    File.Copy(item.SourcePath, targetProgramCs, overwrite: true);
                }
                else
                {
                    string extractDir = Path.Combine(buildRoot, "_pkg_extract");
                    ZipFile.ExtractToDirectory(item.SourcePath, extractDir);

                    string mainScriptDir = Path.Combine(extractDir, "app", "script", "mainscript");
                    string scriptsDir = Path.Combine(extractDir, "app", "script", "scripts");

                    if (!Directory.Exists(mainScriptDir))
                        throw new InvalidOperationException("Paczka nie zawiera folderu 'app/script/mainscript'.");

                    var mainCs = Directory.GetFiles(mainScriptDir, "*.cs").FirstOrDefault()
                        ?? throw new InvalidOperationException("Brak głównego pliku .cs w 'app/script/mainscript'.");

                    File.Copy(mainCs, targetProgramCs, overwrite: true);

                    if (Directory.Exists(scriptsDir))
                    {
                        foreach (var extraFile in Directory.GetFiles(scriptsDir, "*.*", SearchOption.AllDirectories))
                        {
                            string destName = Path.GetFileName(extraFile);
                            if (!destName.Equals("Program.cs", StringComparison.OrdinalIgnoreCase))
                            {
                                File.Copy(extraFile, Path.Combine(buildRoot, destName), overwrite: true);
                            }
                        }
                    }
                }

                // Tworzymy od razu wewnętrzne okno SHARK OS X + przycisk na pasku zadań
                var session = CreateEmbeddedWindowSession(item.Title);

                var loadingLabel = new Label
                {
                    Text = $"Kompilowanie i uruchamianie '{item.Title}' (.NET 10)...",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = _inkMuted,
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold)
                };
                session.HostArea.Controls.Add(loadingLabel);

                var proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "dotnet",
                        Arguments = $"run --project \"{csprojPath}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        WorkingDirectory = buildRoot
                    },
                    EnableRaisingEvents = true
                };

                session.Process = proc;
                proc.Exited += (_, _) =>
                {
                    if (!IsDisposed)
                        BeginInvoke(new Action(() => CloseEmbeddedSession(session, killProcess: false)));
                };

                proc.Start();

                // Czekamy na pojawienie się głównego okna aplikacji (MainWindowHandle) i osadzamy je wewnątrz SHARK OS X
                IntPtr childHwnd = IntPtr.Zero;
                for (int attempt = 0; attempt < 150; attempt++)
                {
                    if (proc.HasExited)
                    {
                        string err = await proc.StandardError.ReadToEndAsync();
                        CloseEmbeddedSession(session, killProcess: false);
                        if (!string.IsNullOrWhiteSpace(err))
                        {
                            MessageBox.Show($"Błąd kompilacji '{item.Title}':\n{err}", "SHARK OS X // Błąd kompilacji", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        return;
                    }

                    proc.Refresh();
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        childHwnd = proc.MainWindowHandle;
                        break;
                    }

                    // W przypadku dotnet run właściwy proces potomny .exe może mieć inne PID niż sam host dotnet
                    var candidate = Process.GetProcessesByName(safeName)
                        .FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero);
                    if (candidate != null)
                    {
                        childHwnd = candidate.MainWindowHandle;
                        session.Process = candidate;
                        candidate.EnableRaisingEvents = true;
                        candidate.Exited += (_, _) =>
                        {
                            if (!IsDisposed)
                                BeginInvoke(new Action(() => CloseEmbeddedSession(session, killProcess: false)));
                        };
                        break;
                    }

                    await Task.Delay(120);
                }

                if (childHwnd != IntPtr.Zero && !session.HostArea.IsDisposed)
                {
                    session.ChildHwnd = childHwnd;
                    session.HostArea.Controls.Remove(loadingLabel);
                    loadingLabel.Dispose();

                    SetParent(childHwnd, session.HostArea.Handle);
                    int style = GetWindowLong(childHwnd, GWL_STYLE);
                    style = (style & ~WS_CAPTION & ~WS_THICKFRAME) | WS_CHILD;
                    SetWindowLong(childHwnd, GWL_STYLE, style);
                    SetWindowPos(childHwnd, IntPtr.Zero, 0, 0, session.HostArea.Width, session.HostArea.Height, SWP_NOZORDER | SWP_FRAMECHANGED);

                    session.HostArea.Resize += (_, _) =>
                    {
                        if (session.ChildHwnd != IntPtr.Zero)
                            MoveWindow(session.ChildHwnd, 0, 0, session.HostArea.Width, session.HostArea.Height, true);
                    };
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Błąd uruchamiania '{item.Title}':\n{ex.Message}",
                    "SHARK OS X // Błąd wykonania",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }

        private EmbeddedWindowSession CreateEmbeddedWindowSession(string title)
        {
            var session = new EmbeddedWindowSession { Title = title };

            int offset = (_runningApps.Count % 5) * 28;
            var frame = new Panel
            {
                Size = new Size(760, 500),
                Location = new Point(140 + offset, 64 + offset),
                BackColor = Color.White,
                Padding = new Padding(1)
            };
            frame.Paint += (_, e) =>
            {
                using var pen = new Pen(Color.FromArgb(148, 163, 184), 1.5f);
                e.Graphics.DrawRectangle(pen, 0, 0, frame.Width - 1, frame.Height - 1);
            };

            // Pasek tytułowy okna wewnątrz SHARK OS X (styl macOS: czerwony zamknij, żółty minimalizuj, zielony maksymalizuj)
            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                BackColor = Color.FromArgb(241, 245, 249)
            };

            var btnClose = CreateWindowTrafficButton("✕", Color.FromArgb(239, 68, 68), 10);
            btnClose.Click += (_, _) => CloseEmbeddedSession(session, killProcess: true);

            var btnMin = CreateWindowTrafficButton("—", Color.FromArgb(245, 158, 11), 38);
            btnMin.Click += (_, _) =>
            {
                frame.Visible = false;
                UpdateTaskbarButtonState(session);
            };

            var btnMax = CreateWindowTrafficButton("□", Color.FromArgb(34, 197, 94), 66);
            bool isMaximized = false;
            Rectangle prevBounds = frame.Bounds;
            btnMax.Click += (_, _) =>
            {
                if (!isMaximized)
                {
                    prevBounds = frame.Bounds;
                    frame.Location = new Point(8, _topBar.Height + 6);
                    frame.Size = new Size(ClientSize.Width - 16, ClientSize.Height - _topBar.Height - _taskbar.Height - 12);
                    isMaximized = true;
                }
                else
                {
                    frame.Bounds = prevBounds;
                    isMaximized = false;
                }
            };

            var lblWinTitle = new Label
            {
                Text = title,
                AutoSize = true,
                Location = new Point(102, 8),
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };

            // Przeciąganie wewnętrznego okna po pulpicie
            bool draggingWin = false;
            Point dragWinStart = Point.Empty;
            void StartWinDrag(object? s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || isMaximized) return;
                draggingWin = true;
                dragWinStart = e.Location;
                frame.BringToFront();
            }
            void MoveWinDrag(object? s, MouseEventArgs e)
            {
                if (!draggingWin) return;
                int nx = Math.Max(0, Math.Min(ClientSize.Width - 120, frame.Left + e.X - dragWinStart.X));
                int ny = Math.Max(_topBar.Height, Math.Min(ClientSize.Height - _taskbar.Height - 40, frame.Top + e.Y - dragWinStart.Y));
                frame.Location = new Point(nx, ny);
            }
            void EndWinDrag(object? s, MouseEventArgs e) => draggingWin = false;

            titleBar.MouseDown += StartWinDrag;
            titleBar.MouseMove += MoveWinDrag;
            titleBar.MouseUp += EndWinDrag;
            lblWinTitle.MouseDown += StartWinDrag;
            lblWinTitle.MouseMove += MoveWinDrag;
            lblWinTitle.MouseUp += EndWinDrag;

            titleBar.Controls.AddRange(new Control[] { btnClose, btnMin, btnMax, lblWinTitle });

            var hostArea = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };

            frame.Controls.Add(hostArea);
            frame.Controls.Add(titleBar);

            // Przycisk otwartej aplikacji na pasku zadań (jak w Windows / macOS)
            var taskBtn = new Button
            {
                Text = $"▣ {title}",
                FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 1, BorderColor = _accentBlue },
                BackColor = Color.White,
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Size = new Size(138, 30),
                Margin = new Padding(0, 1, 6, 0),
                Cursor = Cursors.Hand
            };

            taskBtn.Click += (_, _) =>
            {
                if (!frame.Visible)
                {
                    frame.Visible = true;
                    frame.BringToFront();
                }
                else
                {
                    frame.Visible = false;
                }
                UpdateTaskbarButtonState(session);
            };

            session.FramePanel = frame;
            session.HostArea = hostArea;
            session.TaskbarButton = taskBtn;

            _runningApps.Add(session);
            _runningAppsFlow.Controls.Add(taskBtn);
            Controls.Add(frame);
            frame.BringToFront();
            if (_startMenu.Visible) _startMenu.BringToFront();

            return session;
        }

        private void UpdateTaskbarButtonState(EmbeddedWindowSession session)
        {
            if (session.FramePanel.Visible)
            {
                session.TaskbarButton.BackColor = Color.White;
                session.TaskbarButton.FlatAppearance.BorderColor = _accentBlue;
            }
            else
            {
                session.TaskbarButton.BackColor = Color.FromArgb(226, 232, 240);
                session.TaskbarButton.FlatAppearance.BorderColor = Color.FromArgb(148, 163, 184);
            }
        }

        private void CloseEmbeddedSession(EmbeddedWindowSession session, bool killProcess)
        {
            if (!_runningApps.Contains(session)) return;
            _runningApps.Remove(session);

            if (killProcess)
            {
                try
                {
                    if (session.Process != null && !session.Process.HasExited)
                        session.Process.Kill(entireProcessTree: true);
                }
                catch { }
            }

            if (session.TaskbarButton != null && !session.TaskbarButton.IsDisposed)
            {
                _runningAppsFlow.Controls.Remove(session.TaskbarButton);
                session.TaskbarButton.Dispose();
            }

            if (session.FramePanel != null && !session.FramePanel.IsDisposed)
            {
                Controls.Remove(session.FramePanel);
                session.FramePanel.Dispose();
            }
        }

        private static Button CreateWindowTrafficButton(string text, Color back, int x)
        {
            return new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                FlatAppearance = { BorderSize = 0 },
                BackColor = back,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                Size = new Size(22, 22),
                Location = new Point(x, 6),
                Cursor = Cursors.Hand
            };
        }

        // ================= OKNO BAZY ZAUFANYCH TWÓRCÓW (TURSO) =================
        private void OpenTrustManagerDialog()
        {
            using var dlg = new Form
            {
                Text = "SHARK OS X // Baza Zaufanych Twórców (Turso libSQL)",
                Size = new Size(600, 490),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(248, 250, 252)
            };

            var txtTursoUrl = new TextBox
            {
                Text = _cfg.TursoUrl,
                PlaceholderText = "Turso URL (np. https://twoja-baza.turso.io)",
                Location = new Point(16, 14),
                Size = new Size(550, 26)
            };

            var txtTursoToken = new TextBox
            {
                Text = _cfg.TursoAuthToken,
                PlaceholderText = "Turso Auth Token",
                UseSystemPasswordChar = true,
                Location = new Point(16, 46),
                Size = new Size(420, 26)
            };

            var btnConnect = new Button
            {
                Text = "Połącz i pobierz",
                Location = new Point(444, 45),
                Size = new Size(122, 28),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var list = new ListBox
            {
                Location = new Point(16, 84),
                Size = new Size(550, 210),
                Font = new Font("Consolas", 9.5f)
            };

            void ReloadList()
            {
                list.Items.Clear();
                foreach (var kv in _trustedKeysCache)
                    list.Items.Add($"{kv.Key}  ==>  {kv.Value}");
            }
            ReloadList();

            btnConnect.Click += async (_, _) =>
            {
                _cfg.TursoUrl = txtTursoUrl.Text.Trim();
                _cfg.TursoAuthToken = txtTursoToken.Text.Trim();
                SaveLocalConfig();
                await RefreshTrustedKeysFromTursoAsync(showErrors: true);
                ReloadList();
                ScanRepoAndLayoutItems();
            };

            var txtKey = new TextBox
            {
                PlaceholderText = "Klucz z pliku .keypullozetext",
                Location = new Point(16, 306),
                Size = new Size(268, 26)
            };

            var txtAuthor = new TextBox
            {
                PlaceholderText = "Nazwa twórcy (np. Lotozian)",
                Location = new Point(294, 306),
                Size = new Size(272, 26)
            };

            var btnAdd = new Button
            {
                Text = "➕ Zapisz w Turso",
                Location = new Point(16, 344),
                Size = new Size(268, 36),
                BackColor = _trustGreen,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            btnAdd.Click += async (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(txtKey.Text) || string.IsNullOrWhiteSpace(txtAuthor.Text)) return;
                _cfg.TursoUrl = txtTursoUrl.Text.Trim();
                _cfg.TursoAuthToken = txtTursoToken.Text.Trim();
                SaveLocalConfig();

                try
                {
                    await UpsertTrustedAuthorTursoAsync(txtKey.Text.Trim(), txtAuthor.Text.Trim());
                    await RefreshTrustedKeysFromTursoAsync(showErrors: true);
                    ReloadList();
                    ScanRepoAndLayoutItems();
                    txtKey.Clear();
                    txtAuthor.Clear();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Nie udało się zapisać w Turso:\n{ex.Message}", "SHARK OS X // Turso Error");
                }
            };

            var btnRemove = new Button
            {
                Text = "🗑️ Usuń z Turso",
                Location = new Point(294, 344),
                Size = new Size(272, 36),
                BackColor = Color.FromArgb(239, 68, 68),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            btnRemove.Click += async (_, _) =>
            {
                if (list.SelectedItem is not string line) return;
                string key = line.Split("==>")[0].Trim();
                _cfg.TursoUrl = txtTursoUrl.Text.Trim();
                _cfg.TursoAuthToken = txtTursoToken.Text.Trim();
                SaveLocalConfig();

                try
                {
                    await DeleteTrustedAuthorTursoAsync(key);
                    await RefreshTrustedKeysFromTursoAsync(showErrors: true);
                    ReloadList();
                    ScanRepoAndLayoutItems();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Nie udało się usunąć z Turso:\n{ex.Message}", "SHARK OS X // Turso Error");
                }
            };

            dlg.Controls.AddRange(new Control[] { txtTursoUrl, txtTursoToken, btnConnect, list, txtKey, txtAuthor, btnAdd, btnRemove });
            dlg.ShowDialog(this);
        }

        // ================= KREATOR PACZEK .PLLP / .PULLPIT =================
        private void OpenPackageBuilderDialog()
        {
            using var dlg = new Form
            {
                Text = "SHARK OS X // Kreator paczek .pllp / .pullpit",
                Size = new Size(540, 370),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = Color.FromArgb(248, 250, 252)
            };

            var txtName = new TextBox { PlaceholderText = "Nazwa aplikacji (bez rozszerzenia)", Location = new Point(18, 20), Size = new Size(340, 26) };
            var cmbExt = new ComboBox { Location = new Point(368, 20), Size = new Size(138, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            cmbExt.Items.AddRange(new object[] { ".pllp", ".pullpit" });
            cmbExt.SelectedIndex = 0;

            var txtKey = new TextBox { Text = "LOTOZIAN-MASTER-KEY", PlaceholderText = "Klucz podpisu (.keypullozetext)", Location = new Point(18, 60), Size = new Size(488, 26) };
            var txtMainCs = new TextBox { PlaceholderText = "Ścieżka do mainscript (*.cs)...", Location = new Point(18, 100), Size = new Size(380, 26), ReadOnly = true };
            var btnPickCs = new Button { Text = "Wybierz .cs", Location = new Point(406, 99), Size = new Size(100, 28) };
            btnPickCs.Click += (_, _) =>
            {
                using var ofd = new OpenFileDialog { Filter = "Plik C# (*.cs)|*.cs" };
                if (ofd.ShowDialog() == DialogResult.OK) txtMainCs.Text = ofd.FileName;
            };

            var txtIconPng = new TextBox { PlaceholderText = "Opcjonalna ikona (*.png) do app/icon/...", Location = new Point(18, 140), Size = new Size(380, 26), ReadOnly = true };
            var btnPickPng = new Button { Text = "Wybierz .png", Location = new Point(406, 139), Size = new Size(100, 28) };
            btnPickPng.Click += (_, _) =>
            {
                using var ofd = new OpenFileDialog { Filter = "Obraz PNG (*.png)|*.png" };
                if (ofd.ShowDialog() == DialogResult.OK) txtIconPng.Text = ofd.FileName;
            };

            var txtExtraScripts = new TextBox { PlaceholderText = "Opcjonalny folder dodatkowych skryptów (app/script/scripts)...", Location = new Point(18, 180), Size = new Size(380, 26), ReadOnly = true };
            var btnPickFolder = new Button { Text = "Folder...", Location = new Point(406, 179), Size = new Size(100, 28) };
            btnPickFolder.Click += (_, _) =>
            {
                using var fbd = new FolderBrowserDialog();
                if (fbd.ShowDialog() == DialogResult.OK) txtExtraScripts.Text = fbd.SelectedPath;
            };

            var btnCreate = new Button
            {
                Text = "📦 Spakuj do src_repo",
                Location = new Point(18, 235),
                Size = new Size(488, 42),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };
            btnCreate.Click += (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(txtName.Text) || !File.Exists(txtMainCs.Text))
                {
                    MessageBox.Show("Podaj nazwę aplikacji i wybierz główny plik .cs!", "Brak danych");
                    return;
                }

                string outFile = Path.Combine(_srcRepoPath, $"{txtName.Text.Trim()}{cmbExt.SelectedItem}");
                if (File.Exists(outFile)) File.Delete(outFile);

                using (var zip = ZipFile.Open(outFile, ZipArchiveMode.Create))
                {
                    var keyEntry = zip.CreateEntry("signature.keypullozetext");
                    using (var sw = new StreamWriter(keyEntry.Open(), Encoding.UTF8))
                        sw.Write(txtKey.Text.Trim());

                    if (File.Exists(txtIconPng.Text))
                        zip.CreateEntryFromFile(txtIconPng.Text, "app/icon/icon.png");

                    zip.CreateEntryFromFile(txtMainCs.Text, $"app/script/mainscript/{Path.GetFileName(txtMainCs.Text)}");

                    if (Directory.Exists(txtExtraScripts.Text))
                    {
                        foreach (var f in Directory.GetFiles(txtExtraScripts.Text, "*.*", SearchOption.AllDirectories))
                        {
                            string rel = Path.GetRelativePath(txtExtraScripts.Text, f).Replace('\\', '/');
                            zip.CreateEntryFromFile(f, $"app/script/scripts/{rel}");
                        }
                    }
                }

                ScanRepoAndLayoutItems();
                dlg.Close();
            };

            dlg.Controls.AddRange(new Control[] { txtName, cmbExt, txtKey, txtMainCs, btnPickCs, txtIconPng, btnPickPng, txtExtraScripts, btnPickFolder, btnCreate });
            dlg.ShowDialog(this);
        }

        // ================= WBUDOWANE AI (GEMINI API + ZAPIS DO *.CS) =================
        private void OpenGeminiAssistantDialog()
        {
            string lastAiCode = string.Empty;

            using var dlg = new Form
            {
                Text = "SHARK OS X // Wbudowane AI (Gemini API)",
                Size = new Size(700, 560),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(248, 250, 252)
            };

            var txtApiKey = new TextBox
            {
                Text = _cfg.GeminiApiKey,
                PlaceholderText = "Wklej swój klucz Gemini API (AIza...)",
                UseSystemPasswordChar = true,
                Location = new Point(16, 14),
                Size = new Size(520, 26)
            };
            var btnSaveKey = new Button
            {
                Text = "Zapisz klucz",
                Location = new Point(544, 13),
                Size = new Size(124, 28),
                BackColor = _inkPrimary,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            btnSaveKey.Click += (_, _) =>
            {
                _cfg.GeminiApiKey = txtApiKey.Text.Trim();
                SaveLocalConfig();
                MessageBox.Show("Klucz Gemini API zapisany lokalnie.", "Zapisano");
            };

            var txtChat = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Location = new Point(16, 50),
                Size = new Size(652, 330),
                Font = new Font("Segoe UI", 9.5f),
                BackColor = Color.White,
                Text = "Witaj w SHARK OS X AI! Poproś o aplikację C# (.NET 10 Windows Forms), a potem zapisz kod jako *.cs do src_repo.\r\n\r\n"
            };

            var txtPrompt = new TextBox
            {
                PlaceholderText = "Napisz prompt do Gemini...",
                Location = new Point(16, 392),
                Size = new Size(520, 28)
            };
            var btnSend = new Button
            {
                Text = "Wyślij ✨",
                Location = new Point(544, 391),
                Size = new Size(124, 30),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };

            var txtFileName = new TextBox
            {
                PlaceholderText = "Nazwa pliku .cs w src_repo (np. Kalkulator)",
                Location = new Point(16, 434),
                Size = new Size(420, 28)
            };

            var btnSaveCodeToCs = new Button
            {
                Text = "💾 Zapisz kod do *.cs",
                Location = new Point(444, 433),
                Size = new Size(224, 32),
                BackColor = _trustGreen,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };

            btnSend.Click += async (_, _) =>
            {
                string key = txtApiKey.Text.Trim();
                string prompt = txtPrompt.Text.Trim();
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(prompt)) return;

                txtPrompt.Clear();
                btnSend.Enabled = false;
                txtChat.AppendText($"Ty: {prompt}\r\n");

                try
                {
                    string reply = await CallGeminiApiAsync(key, prompt);
                    lastAiCode = ExtractCodeBlockOrRaw(reply);
                    txtChat.AppendText($"Gemini: {reply}\r\n\r\n");
                }
                catch (Exception ex)
                {
                    txtChat.AppendText($"[Błąd API]: {ex.Message}\r\n\r\n");
                }
                finally
                {
                    btnSend.Enabled = true;
                }
            };

            btnSaveCodeToCs.Click += (_, _) =>
            {
                string rawName = txtFileName.Text.Trim();
                if (string.IsNullOrWhiteSpace(rawName))
                {
                    MessageBox.Show("Wpisz nazwę pliku .cs (np. MojaApka).", "Brak nazwy");
                    return;
                }

                string codeToSave = !string.IsNullOrWhiteSpace(lastAiCode)
                    ? lastAiCode
                    : ExtractCodeBlockOrRaw(txtChat.Text);

                if (string.IsNullOrWhiteSpace(codeToSave))
                {
                    MessageBox.Show("Brak wygenerowanego kodu do zapisania.", "Brak kodu");
                    return;
                }

                string cleanName = Path.GetFileNameWithoutExtension(rawName);
                foreach (char bad in Path.GetInvalidFileNameChars())
                    cleanName = cleanName.Replace(bad, '_');

                string destPath = Path.Combine(_srcRepoPath, $"{cleanName}.cs");
                File.WriteAllText(destPath, codeToSave, Encoding.UTF8);
                ScanRepoAndLayoutItems();

                MessageBox.Show($"Zapisano do:\n{destPath}", "SHARK OS X // Zapisano skrypt .cs");
            };

            dlg.Controls.AddRange(new Control[] { txtApiKey, btnSaveKey, txtChat, txtPrompt, btnSend, txtFileName, btnSaveCodeToCs });
            dlg.ShowDialog(this);
        }

        private static string ExtractCodeBlockOrRaw(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            int startIdx = text.IndexOf("```csharp", StringComparison.OrdinalIgnoreCase);
            if (startIdx >= 0)
            {
                int contentStart = text.IndexOf('\n', startIdx);
                if (contentStart >= 0)
                {
                    int endIdx = text.IndexOf("```", contentStart);
                    if (endIdx > contentStart)
                        return text.Substring(contentStart + 1, endIdx - contentStart - 1).Trim();
                }
            }

            int anyFence = text.IndexOf("```", StringComparison.Ordinal);
            if (anyFence >= 0)
            {
                int contentStart = text.IndexOf('\n', anyFence);
                if (contentStart >= 0)
                {
                    int endIdx = text.IndexOf("```", contentStart);
                    if (endIdx > contentStart)
                        return text.Substring(contentStart + 1, endIdx - contentStart - 1).Trim();
                }
            }

            return text.Trim();
        }

        private static async Task<string> CallGeminiApiAsync(string apiKey, string userPrompt)
        {
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key={Uri.EscapeDataString(apiKey)}";

            var payload = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = "Jesteś wbudowanym asystentem systemu SHARK OS X (C# .NET 10 Windows Forms). Gdy piszesz kod C#, zwracaj kompletny pojedynczy plik z [STAThread] public static void Main() oraz Application.Run(...). Odpowiadaj zwięźle po polsku.\n\nPytanie użytkownika: " + userPrompt }
                        }
                    }
                }
            };

            string jsonBody = JsonSerializer.Serialize(payload);
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(url, content);
            string responseText = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"HTTP {(int)response.StatusCode}: {responseText}");

            using var doc = JsonDocument.Parse(responseText);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            return text ?? "(brak odpowiedzi)";
        }

        // ================= RENDEROWANIE PULPITU =================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int usableHeight = Math.Max(1, ClientSize.Height - _topBar.Height - _taskbar.Height);
            var canvasRect = new Rectangle(0, _topBar.Height, ClientSize.Width, usableHeight);
            using (var grad = new LinearGradientBrush(canvasRect, _bgTop, _bgBottom, LinearGradientMode.Vertical))
                g.FillRectangle(grad, canvasRect);

            if (_items.Count == 0)
            {
                using var emptyFont = new Font("Segoe UI", 11f);
                using var emptyBrush = new SolidBrush(_inkMuted);
                g.DrawString(
                    "Brak aplikacji w src_repo.\nWrzuć pliki *.cs, *.pllp lub *.pullpit albo otwórz Menu Start (🦈 Start).",
                    emptyFont, emptyBrush, new RectangleF(48, 74, ClientSize.Width - 96, 120));
                return;
            }

            var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            foreach (var item in _items)
            {
                var r = item.Bounds;
                r.Offset(0, _scrollOffsetY);

                if (r.Bottom < _topBar.Height || r.Top > ClientSize.Height - _taskbar.Height)
                    continue;

                using var cardPath = CreateRoundedRectangle(r, 22);
                using var fillBrush = new SolidBrush(_cardFill);
                using var borderPen = new Pen(_cardBorder, 1.3f);

                g.FillPath(fillBrush, cardPath);
                g.DrawPath(borderPen, cardPath);

                var iconBox = new Rectangle(r.X + (r.Width - 46) / 2, r.Y + 14, 46, 46);
                if (item.CustomIcon != null)
                {
                    g.DrawImage(item.CustomIcon, iconBox);
                }
                else
                {
                    using var badgePath = CreateRoundedRectangle(iconBox, 12);
                    Color badgeCol = item.IsPackage ? _trustGreen : _accentBlue;
                    using var badgeBrush = new SolidBrush(Color.FromArgb(24, badgeCol));
                    using var badgeFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                    using var badgeTextBrush = new SolidBrush(badgeCol);
                    g.FillPath(badgeBrush, badgePath);
                    g.DrawString(item.IsPackage ? ".PLLP" : ".CS", badgeFont, badgeTextBrush, iconBox, sfCenter);
                }

                if (item.IsPackage)
                {
                    var statusRect = new Rectangle(r.X + 14, r.Y + 64, r.Width - 28, 17);
                    using var stFont = new Font("Segoe UI", 7.2f, FontStyle.Bold);
                    using var stBrush = new SolidBrush(item.IsTrusted ? _trustGreen : _warnAmber);
                    string stText = item.IsTrusted ? $"✓ {item.TrustedAuthorName}" : "⚠ Nieznany podpis";
                    g.DrawString(stText, stFont, stBrush, statusRect, sfCenter);
                }

                var titleRect = new RectangleF(r.X + 6, r.Y + 82, r.Width - 12, 32);
                using var titleFont = new Font("Segoe UI", 8.8f, FontStyle.Bold);
                using var titleBrush = new SolidBrush(_inkPrimary);
                g.DrawString(item.Title, titleFont, titleBrush, titleRect, sfCenter);
            }
        }

        private static GraphicsPath CreateRoundedRectangle(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SharkOSXForm());
        }
    }
}
