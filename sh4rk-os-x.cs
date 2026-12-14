#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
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

// ================= LINKI GITHUB / RAW NA GÓRZE KODU =================
internal static class SharkRawLinks
{
    public const string OsLogoRawUrl = "https://github.com/fortunanikodem00-a11y/sharkos/blob/content-load/SH4RK%20OS%20logo.png?raw=true";
    public const string StoreLogoRawUrl = "https://github.com/fortunanikodem00-a11y/sharkos/blob/content-load/pullpit-store-logo.png?raw=true";
    public const string WallpaperAviRawUrl = "https://github.com/fortunanikodem00-a11y/sharkos/raw/refs/heads/content-load/shark-os.avi";
    public const string FontTtfRawUrl = "https://github.com/fortunanikodem00-a11y/sharkos/raw/refs/heads/content-load/OpenMojiCOLRv0%20(1).ttf";

    // Bezpośrednie czytanie zawartości repozytorium GitHub (nie JSON manifest!)
    public const string StoreGitHubContentsApiUrl = "https://api.github.com/repos/fortunanikodem00-a11y/sh4rk-store/contents";
public const string StoreGitHubRawBaseUrl = "https://raw.githubusercontent.com/fortunanikodem00-a11y/sh4rk-store/main";
}

namespace SharkOSX.PullPit
{
    public sealed class LocalConfigModel
    {
        public string TursoUrl { get; set; } = "hobby-os-hobbyos.aws-eu-central-1.turso.io";
        public string TursoAuthToken { get; set; } = "eyJhbGciOiJFZERTQSIsInR5cCI6IkpXVCJ9.eyJhIjoicm8iLCJpYXQiOjE3OTcxODc5NzcsImlkIjoiMDFhMjZmZTMtOGYwMS03MGNjLThhZDYtMjBlY2QyNmFjN2JkIiwia2lkIjoiYWgzV1pTcWEyRXFpZXoyVnVtWDBWN3VneGtqSWN3dFNLa0twMHE4TkFUYyIsInJpZCI6IjI2YjQzMDg0LTI0ZDctNGVjMS1hMWJlLTIyMGI4NjllNzNlMCJ9.iyzCWIMSLbucSV9Cee-jC3sd4E6TXUVhQ6_HLzfBNCGU4ute4eLEl5oPdb-Q_Sxc6221gtXwKakmE4K7OEWICA";
        public string GeminiApiKey { get; set; } = string.Empty;
        public bool IsMuted { get; set; } = false;

        public string OsLogoRawUrl { get; set; } = SharkRawLinks.OsLogoRawUrl;
        public string StoreLogoRawUrl { get; set; } = SharkRawLinks.StoreLogoRawUrl;
        public string WallpaperAviRawUrl { get; set; } = SharkRawLinks.WallpaperAviRawUrl;
        public string FontRawUrl { get; set; } = SharkRawLinks.FontTtfRawUrl;
        public string StoreContentsApiUrl { get; set; } = SharkRawLinks.StoreGitHubContentsApiUrl;
        public string StoreRawBaseUrl { get; set; } = SharkRawLinks.StoreGitHubRawBaseUrl;

        public string SelectedFontName { get; set; } = "GitHubDefault";
        public float FontSize { get; set; } = 9.5f;

        // "Admin" = współdzielony src_repo; pozostali = users/<user>/src_repo
        public string CurrentUser { get; set; } = "Admin";
        public List<string> Users { get; set; } = new() { "Admin" };
    }

    public sealed class GitHubRepoFileEntry
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;
        public long Size { get; set; }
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
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

        private readonly string _baseDir;
        private readonly string _sharedRepoPath;
        private readonly string _usersRootPath;
        private readonly string _assetsCachePath;
        private readonly string _localCfgPath;

        private LocalConfigModel _cfg = new();
        private Dictionary<string, string> _trustedKeysCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly List<DesktopAppItem> _items = new();
        private readonly List<EmbeddedWindowSession> _runningApps = new();
        private readonly List<string> _topLogs = new();

        private readonly System.Windows.Forms.Timer _clockTimer = new();
        private readonly System.Windows.Forms.Timer _animTimer = new();

        // Logi zawsze na samej górze
        private readonly Panel _topLogBanner = new();
        private readonly Label _topLogLabel = new();

        private readonly Panel _topBar = new();
        private readonly Label _topClockLabel = new();
        private readonly Label _userBadgeLabel = new();
        private readonly Panel _taskbar = new();
        private readonly FlowLayoutPanel _runningAppsFlow = new();
        private readonly Panel _startMenu = new();
        private readonly Button _btnMute = new();

        // Ekran blokady
        private readonly Panel _lockScreen = new();
        private readonly ComboBox _lockUserCombo = new();
        private readonly TextBox _lockPassInput = new();
        private readonly Label _lockStatusLabel = new();

        // Zasoby z GitHub RAW
        private readonly PrivateFontCollection _githubFonts = new();
        private FontFamily? _githubFontFamily;
        private Image? _githubOsLogoImage;
        private Image? _githubStoreLogoImage;
        private string? _localAviPath;
        private int _aviFrameTick = 0;

        private int _scrollOffsetY = 0;
        private DesktopAppItem? _draggingItem = null;
        private Point _dragOffset = Point.Empty;
        private Point _mouseDownLocation = Point.Empty;
        private bool _isDragging = false;

        private readonly Color _bgTop = Color.FromArgb(24, 34, 54);
        private readonly Color _bgBottom = Color.FromArgb(15, 23, 42);
        private readonly Color _cardFill = Color.FromArgb(235, 255, 255, 255);
        private readonly Color _cardBorder = Color.FromArgb(190, 203, 213, 224);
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
            Text = "SHARK OS X // Pull-Pit · GitHub Repo Store · RAM Icon Check · Users · Lock";
            Size = new Size(1340, 860);
            MinimumSize = new Size(1020, 640);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;

            if (!_http.DefaultRequestHeaders.UserAgent.Any())
                _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SharkOSX", "1.0"));

            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _sharedRepoPath = Path.Combine(_baseDir, "src_repo");
            _usersRootPath = Path.Combine(_baseDir, "users");
            _assetsCachePath = Path.Combine(_baseDir, "github_assets");
            _localCfgPath = Path.Combine(_baseDir, "sharkosx_cfg.json");

            Directory.CreateDirectory(_sharedRepoPath);
            Directory.CreateDirectory(_usersRootPath);
            Directory.CreateDirectory(_assetsCachePath);

            LoadLocalConfig();
            EnsureUserDirectoriesExist();

            BuildTopLogBanner();
            BuildChrome();
            BuildStartMenu();
            BuildLockScreen();

            ApplyActiveFont();
            UpdateMuteButtonAppearance();
            UpdateUserBadge();
            ScanRepoAndLayoutItems();

            _clockTimer.Interval = 1000;
            _clockTimer.Tick += (_, _) => UpdateClock();
            _clockTimer.Start();
            UpdateClock();

            _animTimer.Interval = 60;
            _animTimer.Tick += (_, _) =>
            {
                _aviFrameTick++;
                if (!_lockScreen.Visible)
                    Invalidate();
            };
            _animTimer.Start();

            LogTop("SHARK OS X uruchomiony. Pobieranie logo OS, logo sklepu, tapety AVI, czcionki i bazy Turso...");

            Shown += async (_, _) =>
            {
                await LoadGitHubAssetsAsync();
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

        // ================= LOGI ZAWSZE NA SAMEJ GÓRZE =================
        private void LogTop(string message)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {message}";
            _topLogs.Insert(0, line);
            if (_topLogs.Count > 400) _topLogs.RemoveAt(_topLogs.Count - 1);

            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => _topLogLabel.Text = "📋 " + line));
            }
            else
            {
                _topLogLabel.Text = "📋 " + line;
            }
        }

        private void BuildTopLogBanner()
        {
            _topLogBanner.Dock = DockStyle.Top;
            _topLogBanner.Height = 28;
            _topLogBanner.BackColor = Color.FromArgb(15, 23, 42);
            _topLogBanner.Cursor = Cursors.Hand;

            _topLogLabel.Dock = DockStyle.Fill;
            _topLogLabel.TextAlign = ContentAlignment.MiddleLeft;
            _topLogLabel.Padding = new Padding(12, 0, 12, 0);
            _topLogLabel.ForeColor = Color.FromArgb(56, 189, 248);
            _topLogLabel.Font = new Font("Consolas", 8.8f, FontStyle.Bold);
            _topLogLabel.Text = "📋 Start...";

            _topLogBanner.Click += (_, _) => OpenFullLogsDialog();
            _topLogLabel.Click += (_, _) => OpenFullLogsDialog();

            _topLogBanner.Controls.Add(_topLogLabel);
            Controls.Add(_topLogBanner);
        }

        private void OpenFullLogsDialog()
        {
            using var dlg = new Form
            {
                Text = "SHARK OS X // Wszystkie logi",
                Size = new Size(880, 520),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(15, 23, 42)
            };

            var txt = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.FromArgb(226, 232, 240),
                Font = new Font("Consolas", 9.5f),
                Text = string.Join(Environment.NewLine, _topLogs)
            };

            dlg.Controls.Add(txt);
            dlg.ShowDialog(this);
        }

        // ================= KONFIGURACJA, UŻYTKOWNICY I HASŁA W TXT =================
        private static string SanitizeName(string raw)
        {
            string s = new string(raw.Trim().Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
            return string.IsNullOrWhiteSpace(s) ? "User" : s;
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
            catch (Exception ex)
            {
                _cfg = new LocalConfigModel();
                LogTop($"Błąd odczytu konfiguracji: {ex.Message}");
            }

            if (!_cfg.Users.Any(u => u.Equals("Admin", StringComparison.OrdinalIgnoreCase)))
                _cfg.Users.Insert(0, "Admin");

            if (string.IsNullOrWhiteSpace(_cfg.CurrentUser))
                _cfg.CurrentUser = "Admin";
        }

        private void SaveLocalConfig()
        {
            var opts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(_localCfgPath, JsonSerializer.Serialize(_cfg, opts), Encoding.UTF8);
        }

        private void EnsureUserDirectoriesExist()
        {
            foreach (var u in _cfg.Users)
            {
                if (u.Equals("Admin", StringComparison.OrdinalIgnoreCase)) continue;
                string uDir = GetUserFolderPath(u);
                Directory.CreateDirectory(uDir);
                Directory.CreateDirectory(Path.Combine(uDir, "src_repo"));
                string passTxt = GetUserPasswordTxtPath(u);
                if (!File.Exists(passTxt))
                    File.WriteAllText(passTxt, string.Empty, Encoding.UTF8);
            }
        }

        private string GetUserFolderPath(string username) => Path.Combine(_usersRootPath, SanitizeName(username));
        private string GetUserPasswordTxtPath(string username) => Path.Combine(GetUserFolderPath(username), "password.txt");

        private string GetActiveRepoPath()
        {
            // Konto Admin / wspólne pozostaje w głównym src_repo; reszta ma swoje foldery w users/<user>/src_repo
            if (_cfg.CurrentUser.Equals("Admin", StringComparison.OrdinalIgnoreCase))
                return _sharedRepoPath;

            string userRepo = Path.Combine(GetUserFolderPath(_cfg.CurrentUser), "src_repo");
            Directory.CreateDirectory(userRepo);
            return userRepo;
        }

        private string? ReadUserPasswordTxt(string username)
        {
            if (username.Equals("Admin", StringComparison.OrdinalIgnoreCase)) return null;
            string path = GetUserPasswordTxtPath(username);
            if (!File.Exists(path)) return null;
            string txt = File.ReadAllText(path, Encoding.UTF8).Trim();
            return string.IsNullOrEmpty(txt) ? null : txt;
        }

        private void UpdateUserBadge()
        {
            string info = _cfg.CurrentUser.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                ? "Wspólny src_repo"
                : $"users/{SanitizeName(_cfg.CurrentUser)}/src_repo";
            _userBadgeLabel.Text = $"👤 {_cfg.CurrentUser} ({info})";
        }

        // ================= ZASOBY Z GITHUB RAW: LOGO OS, LOGO SKLEPU, TAPETA AVI, CZCIONKA =================
        private async Task<Image?> DownloadImageFromRawAsync(string url, string label)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            try
            {
                LogTop($"Pobieranie {label} z GitHub RAW: {url}");
                byte[] bytes = await _http.GetByteArrayAsync(url);
                using var ms = new MemoryStream(bytes);
                using var img = Image.FromStream(ms);
                LogTop($"Załadowano {label} z GitHub RAW.");
                return new Bitmap(img);
            }
            catch (Exception ex)
            {
                LogTop($"{label} RAW niedostępne ({ex.Message}).");
                return null;
            }
        }

        private async Task LoadGitHubAssetsAsync()
        {
            var osLogo = await DownloadImageFromRawAsync(_cfg.OsLogoRawUrl, "logo SHARK OS X");
            if (osLogo != null) { _githubOsLogoImage?.Dispose(); _githubOsLogoImage = osLogo; }

            var storeLogo = await DownloadImageFromRawAsync(_cfg.StoreLogoRawUrl, "logo sklepu");
            if (storeLogo != null) { _githubStoreLogoImage?.Dispose(); _githubStoreLogoImage = storeLogo; }

            if (!string.IsNullOrWhiteSpace(_cfg.WallpaperAviRawUrl))
            {
                try
                {
                    LogTop($"Pobieranie tapety AVI z GitHub RAW: {_cfg.WallpaperAviRawUrl}");
                    byte[] aviBytes = await _http.GetByteArrayAsync(_cfg.WallpaperAviRawUrl);
                    string aviFile = Path.Combine(_assetsCachePath, "wallpaper.avi");
                    await File.WriteAllBytesAsync(aviFile, aviBytes);
                    _localAviPath = aviFile;
                    LogTop($"Tapeta AVI pobrana ({aviBytes.Length / 1024} KB).");
                }
                catch (Exception ex)
                {
                    LogTop($"Tapeta AVI RAW niedostępna ({ex.Message}) — aktywna tapeta awaryjna.");
                }
            }

            if (!string.IsNullOrWhiteSpace(_cfg.FontRawUrl))
            {
                try
                {
                    LogTop($"Pobieranie czcionki z GitHub RAW: {_cfg.FontRawUrl}");
                    byte[] fontBytes = await _http.GetByteArrayAsync(_cfg.FontRawUrl);
                    string fontFile = Path.Combine(_assetsCachePath, "GitHubFont.ttf");
                    await File.WriteAllBytesAsync(fontFile, fontBytes);
                    _githubFonts.AddFontFile(fontFile);
                    _githubFontFamily = _githubFonts.Families.FirstOrDefault();
                    if (_githubFontFamily != null)
                    {
                        ApplyActiveFont();
                        LogTop($"Czcionka z GitHub RAW aktywna: {_githubFontFamily.Name}");
                    }
                }
                catch (Exception ex)
                {
                    LogTop($"Czcionka RAW niedostępna ({ex.Message}) — użyto systemowej.");
                }
            }

            Invalidate();
        }

        private Font CreateActiveFont(float? customSize = null, FontStyle style = FontStyle.Regular)
        {
            float size = customSize ?? _cfg.FontSize;
            try
            {
                if (_cfg.SelectedFontName.Equals("GitHubDefault", StringComparison.OrdinalIgnoreCase) && _githubFontFamily != null)
                    return new Font(_githubFontFamily, size, style);

                if (!string.IsNullOrWhiteSpace(_cfg.SelectedFontName) &&
                    !_cfg.SelectedFontName.Equals("GitHubDefault", StringComparison.OrdinalIgnoreCase))
                    return new Font(_cfg.SelectedFontName, size, style);
            }
            catch { }

            return new Font("Segoe UI", size, style);
        }

        private void ApplyActiveFont()
        {
            using var f = CreateActiveFont();
            Font = new Font(f.FontFamily, _cfg.FontSize, FontStyle.Regular);
            Invalidate();
        }

        // ================= SKLEP PRZEZ CZYTANIE PLIKÓW GITHUBA + LOGO SKLEPU + IKONY W RAM =================
        private async Task OpenGitHubRepoStoreDialogAsync()
        {
            if (_githubStoreLogoImage == null && !string.IsNullOrWhiteSpace(_cfg.StoreLogoRawUrl))
            {
                _githubStoreLogoImage = await DownloadImageFromRawAsync(_cfg.StoreLogoRawUrl, "logo sklepu");
            }

            using var dlg = new Form
            {
                Text = "SHARK OS X // Sklep z repozytorium GitHub (bez JSON · ikony w RAM)",
                Size = new Size(820, 560),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(248, 250, 252)
            };

            var pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 64,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(12, 8, 12, 8)
            };

            var picStoreLogo = new PictureBox
            {
                Size = new Size(46, 46),
                Location = new Point(12, 9),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = _githubStoreLogoImage
            };

            var lblStoreTitle = new Label
            {
                Text = "SKLEP GITHUB RAW — bezpośredni odczyt plików z repozytorium",
                Location = new Point(68, 10),
                Size = new Size(680, 22),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold)
            };

            var lblStoreSub = new Label
            {
                Text = "Paczki .pllp / .pullpit i .cs są sprawdzane w RAM bez zapisywania całego archiwum na dysk",
                Location = new Point(68, 33),
                Size = new Size(710, 20),
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 8.5f)
            };

            pnlHeader.Controls.AddRange(new Control[] { picStoreLogo, lblStoreTitle, lblStoreSub });

            var lblApi = new Label { Text = "GitHub Contents API:", Location = new Point(16, 76), Size = new Size(135, 24) };
            var txtApiUrl = new TextBox { Text = _cfg.StoreContentsApiUrl, Location = new Point(155, 74), Size = new Size(495, 26) };

            var btnScanRepo = new Button
            {
                Text = "🔍 Czytaj GitHub",
                Location = new Point(658, 73),
                Size = new Size(134, 28),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var lblRawBase = new Label { Text = "RAW Base URL:", Location = new Point(16, 106), Size = new Size(135, 24) };
            var txtRawBase = new TextBox { Text = _cfg.StoreRawBaseUrl, Location = new Point(155, 104), Size = new Size(637, 26) };

            var lv = new ListView
            {
                Location = new Point(16, 138),
                Size = new Size(776, 290),
                View = View.Details,
                FullRowSelect = true,
                GridLines = true
            };
            lv.Columns.Add("Plik w repozytorium", 260);
            lv.Columns.Add("Rozmiar (B)", 100);
            lv.Columns.Add("Ikona (RAM)", 150);
            lv.Columns.Add("RAW Download URL", 250);

            var picRamIcon = new PictureBox
            {
                Location = new Point(16, 438),
                Size = new Size(64, 64),
                BorderStyle = BorderStyle.FixedSingle,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.White
            };

            var btnCheckIconRam = new Button
            {
                Text = "⚡ Sprawdź ikonę w RAM",
                Location = new Point(92, 450),
                Size = new Size(190, 40),
                BackColor = _warnAmber,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };

            var btnInstallToRepo = new Button
            {
                Text = "⬇️ Pobierz do aktywnego src_repo",
                Location = new Point(292, 450),
                Size = new Size(230, 40),
                BackColor = _trustGreen,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };

            List<GitHubRepoFileEntry> repoEntries = new();
            Dictionary<string, byte[]> ramDownloadedCache = new(StringComparer.OrdinalIgnoreCase);

            string ResolveRawUrl(string fileName, string? apiDownloadUrl)
            {
                string rawBase = txtRawBase.Text.Trim().TrimEnd('/');
                if (!string.IsNullOrWhiteSpace(rawBase))
                    return $"{rawBase}/{fileName}";
                return apiDownloadUrl ?? string.Empty;
            }

            // Rozpakowuje paczkę w RAM i szuka app/icon/*.png bez zapisywania na dysk
            Image? ExtractIconFromPackageInRam(byte[] zipBytes)
            {
                using var ms = new MemoryStream(zipBytes, writable: false);
                using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
                var iconEntry = zip.Entries.FirstOrDefault(e =>
                    (e.FullName.StartsWith("app/icon/", StringComparison.OrdinalIgnoreCase) ||
                     e.FullName.StartsWith("app\\icon\\", StringComparison.OrdinalIgnoreCase)) &&
                    e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

                if (iconEntry == null) return null;

                using var entryStream = iconEntry.Open();
                using var imgMem = new MemoryStream();
                entryStream.CopyTo(imgMem);
                imgMem.Position = 0;
                using var tmpImg = Image.FromStream(imgMem);
                return new Bitmap(tmpImg);
            }

            async Task FetchGitHubDirectoryAsync()
            {
                _cfg.StoreContentsApiUrl = txtApiUrl.Text.Trim();
                _cfg.StoreRawBaseUrl = txtRawBase.Text.Trim();
                SaveLocalConfig();

                lv.Items.Clear();
                repoEntries.Clear();

                try
                {
                    LogTop($"Czytanie plików z GitHub API: {_cfg.StoreContentsApiUrl}");
                    string json = await _http.GetStringAsync(_cfg.StoreContentsApiUrl);
                    using var doc = JsonDocument.Parse(json);

                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        string type = el.TryGetProperty("type", out var tProp) ? tProp.GetString() ?? "" : "";
                        string name = el.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? "" : "";
                        if (!type.Equals("file", StringComparison.OrdinalIgnoreCase)) continue;

                        string ext = Path.GetExtension(name).ToLowerInvariant();
                        if (ext is not (".pllp" or ".pullpit" or ".cs")) continue;

                        string path = el.TryGetProperty("path", out var pProp) ? pProp.GetString() ?? name : name;
                        string dlUrl = el.TryGetProperty("download_url", out var dProp) ? dProp.GetString() ?? "" : "";
                        long size = el.TryGetProperty("size", out var sProp) && sProp.TryGetInt64(out var sz) ? sz : 0;

                        string finalRawUrl = ResolveRawUrl(name, dlUrl);

                        var entry = new GitHubRepoFileEntry
                        {
                            Name = name,
                            Path = path,
                            Type = type,
                            DownloadUrl = finalRawUrl,
                            Size = size
                        };
                        repoEntries.Add(entry);

                        var item = new ListViewItem(name);
                        item.SubItems.Add(size.ToString());
                        item.SubItems.Add(ext is ".pllp" or ".pullpit" ? "Gotowe do sprawdzenia w RAM" : "Skrypt .cs (brak paczki)");
                        item.SubItems.Add(finalRawUrl);
                        item.Tag = entry;
                        lv.Items.Add(item);
                    }

                    LogTop($"Znaleziono {repoEntries.Count} paczek/skryptów bezpośrednio w repozytorium GitHub.");
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd odczytu repozytorium GitHub: {ex.Message}");
                    MessageBox.Show($"Nie udało się odczytać plików z GitHub:\n{ex.Message}", "SHARK OS X // GitHub Store");
                }
            }

            btnScanRepo.Click += async (_, _) => await FetchGitHubDirectoryAsync();

            btnCheckIconRam.Click += async (_, _) =>
            {
                if (lv.SelectedItems.Count == 0) return;
                var selectedItem = lv.SelectedItems[0];
                var entry = (GitHubRepoFileEntry)selectedItem.Tag!;

                try
                {
                    if (!ramDownloadedCache.TryGetValue(entry.DownloadUrl, out byte[]? bytes))
                    {
                        LogTop($"Pobieranie '{entry.Name}' do pamięci RAM (bez zapisu na dysk)...");
                        bytes = await _http.GetByteArrayAsync(entry.DownloadUrl);
                        ramDownloadedCache[entry.DownloadUrl] = bytes;
                    }

                    string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                    if (ext is ".pllp" or ".pullpit")
                    {
                        var icon = ExtractIconFromPackageInRam(bytes);
                        picRamIcon.Image?.Dispose();
                        picRamIcon.Image = icon;
                        selectedItem.SubItems[2].Text = icon != null ? "✓ Ikona OK (w RAM)" : "Brak app/icon/*.png";
                        LogTop($"Sprawdzono ikonę '{entry.Name}' w RAM: {(icon != null ? "znaleziono" : "brak")}.");
                    }
                    else
                    {
                        selectedItem.SubItems[2].Text = "Plik .cs (bez ikony ZIP)";
                    }
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd sprawdzania w RAM '{entry.Name}': {ex.Message}");
                    MessageBox.Show($"Błąd sprawdzania paczki w RAM:\n{ex.Message}", "SHARK OS X // RAM Check");
                }
            };

            btnInstallToRepo.Click += async (_, _) =>
            {
                if (lv.SelectedItems.Count == 0) return;
                var entry = (GitHubRepoFileEntry)lv.SelectedItems[0].Tag!;
                string destDir = GetActiveRepoPath();
                string destFile = Path.Combine(destDir, entry.Name);

                try
                {
                    if (!ramDownloadedCache.TryGetValue(entry.DownloadUrl, out byte[]? bytes))
                    {
                        LogTop($"Pobieranie '{entry.Name}' z GitHub RAW...");
                        bytes = await _http.GetByteArrayAsync(entry.DownloadUrl);
                    }

                    await File.WriteAllBytesAsync(destFile, bytes);
                    LogTop($"Zapisano '{entry.Name}' do {destDir}");
                    ScanRepoAndLayoutItems();
                    MessageBox.Show($"Pobrano '{entry.Name}' do:\n{destFile}", "SHARK OS X // Sklep");
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd pobierania '{entry.Name}': {ex.Message}");
                    MessageBox.Show($"Błąd pobierania:\n{ex.Message}", "SHARK OS X // Błąd");
                }
            };

            dlg.Controls.AddRange(new Control[]
            {
                pnlHeader, lblApi, txtApiUrl, btnScanRepo, lblRawBase, txtRawBase,
                lv, picRamIcon, btnCheckIconRam, btnInstallToRepo
            });

            _ = FetchGitHubDirectoryAsync();
            dlg.ShowDialog(this);
        }

        // ================= TURSO (ZAUFANI TWÓRCY) =================
        private async Task RefreshTrustedKeysFromTursoAsync(bool showErrors)
        {
            if (string.IsNullOrWhiteSpace(_cfg.TursoUrl) || string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
            {
                if (showErrors)
                    MessageBox.Show("Uzupełnij URL oraz Auth Token bazy Turso w Ustawieniach.", "SHARK OS X // Turso");
                return;
            }

            try
            {
                string endpoint = _cfg.TursoUrl.Trim().TrimEnd('/');
                if (!endpoint.EndsWith("/v2/pipeline", StringComparison.OrdinalIgnoreCase))
                    endpoint += "/v2/pipeline";

                var payload = new
                {
                    requests = new object[]
                    {
                        new { type = "execute", stmt = new { sql = "CREATE TABLE IF NOT EXISTS trusted_authors (sign_key TEXT PRIMARY KEY, author_name TEXT NOT NULL)" } },
                        new { type = "execute", stmt = new { sql = "SELECT sign_key, author_name FROM trusted_authors" } },
                        new { type = "close" }
                    }
                };

                string jsonPayload = JsonSerializer.Serialize(payload);
                using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.TursoAuthToken.Trim());
                req.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                using var resp = await _http.SendAsync(req);
                string respText = await resp.Content.ReadAsStringAsync();

                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {respText}");

                var newCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                using var doc = JsonDocument.Parse(respText);
                if (doc.RootElement.TryGetProperty("results", out var resultsArr) && resultsArr.GetArrayLength() >= 2)
                {
                    var selectRes = resultsArr[1];
                    if (selectRes.TryGetProperty("response", out var rObj) &&
                        rObj.TryGetProperty("result", out var resObj) &&
                        resObj.TryGetProperty("rows", out var rowsArr))
                    {
                        foreach (var row in rowsArr.EnumerateArray())
                        {
                            if (row.GetArrayLength() >= 2)
                            {
                                string? keyVal = row[0].TryGetProperty("value", out var kV) ? kV.GetString() : null;
                                string? nameVal = row[1].TryGetProperty("value", out var nV) ? nV.GetString() : null;
                                if (!string.IsNullOrWhiteSpace(keyVal) && !string.IsNullOrWhiteSpace(nameVal))
                                    newCache[keyVal.Trim()] = nameVal.Trim();
                            }
                        }
                    }
                }

                _trustedKeysCache = newCache;
                LogTop($"Zsynchronizowano {_trustedKeysCache.Count} zaufanych kluczy z bazy Turso.");
            }
            catch (Exception ex)
            {
                LogTop($"Błąd Turso: {ex.Message}");
                if (showErrors)
                    MessageBox.Show($"Błąd połączenia z bazą Turso:\n{ex.Message}", "SHARK OS X // Błąd Turso");
            }
        }

        // ================= SKANOWANIE AKTYWNEGO REPOZYTORIUM =================
        private void ScanRepoAndLayoutItems()
        {
            foreach (var it in _items)
                it.CustomIcon?.Dispose();
            _items.Clear();

            string activeRepo = GetActiveRepoPath();
            if (!Directory.Exists(activeRepo))
                Directory.CreateDirectory(activeRepo);

            var files = Directory.GetFiles(activeRepo, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    return ext is ".cs" or ".pllp" or ".pullpit";
                })
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                bool isPkg = ext is ".pllp" or ".pullpit";
                string title = Path.GetFileNameWithoutExtension(file);
                string authorKey = string.Empty;
                Image? icon = null;

                if (isPkg)
                {
                    TryReadPackageMetadata(file, out authorKey, out icon);
                }

                _trustedKeysCache.TryGetValue(authorKey, out string? trustedName);

                _items.Add(new DesktopAppItem
                {
                    SourcePath = file,
                    Title = title,
                    IsPackage = isPkg,
                    AuthorKey = authorKey,
                    TrustedAuthorName = trustedName ?? string.Empty,
                    CustomIcon = icon
                });
            }

            LayoutDesktopIcons();
            LogTop($"Skan '{activeRepo}': {_items.Count} pozycji.");
            Invalidate();
        }

        private static void TryReadPackageMetadata(string pkgPath, out string authorKey, out Image? icon)
        {
            authorKey = string.Empty;
            icon = null;

            try
            {
                using var zip = ZipFile.OpenRead(pkgPath);
                var keyEntry = zip.Entries.FirstOrDefault(e =>
                    !e.FullName.Contains('/') &&
                    !e.FullName.Contains('\\') &&
                    e.Name.EndsWith(".keypullozetext", StringComparison.OrdinalIgnoreCase));

                if (keyEntry != null)
                {
                    using var sr = new StreamReader(keyEntry.Open(), Encoding.UTF8);
                    authorKey = sr.ReadToEnd().Trim();
                }

                var iconEntry = zip.Entries.FirstOrDefault(e =>
                    (e.FullName.StartsWith("app/icon/", StringComparison.OrdinalIgnoreCase) ||
                     e.FullName.StartsWith("app\\icon\\", StringComparison.OrdinalIgnoreCase)) &&
                    e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

                if (iconEntry != null)
                {
                    using var es = iconEntry.Open();
                    using var ms = new MemoryStream();
                    es.CopyTo(ms);
                    ms.Position = 0;
                    using var tmp = Image.FromStream(ms);
                    icon = new Bitmap(tmp);
                }
            }
            catch { }
        }

        private void LayoutDesktopIcons()
        {
            int startX = 28;
            int startY = 82 - _scrollOffsetY;
            int cellW = 128;
            int cellH = 126;
            int usableW = Math.Max(320, ClientSize.Width - 48);
            int cols = Math.Max(1, usableW / cellW);

            for (int i = 0; i < _items.Count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                _items[i].Bounds = new Rectangle(startX + c * cellW, startY + r * cellH, 108, 108);
            }
        }

        // ================= GÓRNY PASEK, PASEK ZADAŃ I MENU START =================
        private void BuildChrome()
        {
            _topBar.Dock = DockStyle.Top;
            _topBar.Height = 36;
            _topBar.BackColor = Color.FromArgb(241, 245, 249);
            _topBar.Padding = new Padding(12, 0, 12, 0);

            var lblBrand = new Label
            {
                Text = "🦈 SHARK OS X",
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = _inkPrimary,
                AutoSize = true,
                Location = new Point(14, 8)
            };

            _userBadgeLabel.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            _userBadgeLabel.ForeColor = _accentBlue;
            _userBadgeLabel.AutoSize = true;
            _userBadgeLabel.Location = new Point(165, 10);

            var btnLockTop = new Button
            {
                Text = "🔒 Zablokuj",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Size = new Size(92, 24),
                Location = new Point(460, 6),
                Cursor = Cursors.Hand
            };
            btnLockTop.FlatAppearance.BorderSize = 0;
            btnLockTop.Click += (_, _) => ShowLockScreen();

            _topClockLabel.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _topClockLabel.ForeColor = _inkPrimary;
            _topClockLabel.AutoSize = true;
            _topClockLabel.Location = new Point(Width - 220, 10);
            _topClockLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _topBar.Controls.AddRange(new Control[] { lblBrand, _userBadgeLabel, btnLockTop, _topClockLabel });
            Controls.Add(_topBar);

            _taskbar.Dock = DockStyle.Bottom;
            _taskbar.Height = 48;
            _taskbar.BackColor = Color.FromArgb(241, 245, 249);
            _taskbar.Padding = new Padding(10, 6, 10, 6);

            var btnStart = new Button
            {
                Text = "🦈 Start",
                FlatStyle = FlatStyle.Flat,
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Size = new Size(88, 34),
                Location = new Point(10, 7),
                Cursor = Cursors.Hand
            };
            btnStart.FlatAppearance.BorderSize = 0;
            btnStart.Click += (_, _) => ToggleStartMenu();

            var btnRefresh = new Button
            {
                Text = "↻",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                Size = new Size(36, 34),
                Location = new Point(104, 7),
                Cursor = Cursors.Hand
            };
            btnRefresh.FlatAppearance.BorderSize = 0;
            btnRefresh.Click += (_, _) => ScanRepoAndLayoutItems();

            var btnStore = new Button
            {
                Text = "🛒 Sklep GitHub",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Size = new Size(118, 34),
                Location = new Point(146, 7),
                Cursor = Cursors.Hand
            };
            btnStore.FlatAppearance.BorderSize = 0;
            btnStore.Click += async (_, _) => await OpenGitHubRepoStoreDialogAsync();

            _runningAppsFlow.Location = new Point(272, 7);
            _runningAppsFlow.Size = new Size(Math.Max(200, Width - 420), 34);
            _runningAppsFlow.FlowDirection = FlowDirection.LeftToRight;
            _runningAppsFlow.WrapContents = false;
            _runningAppsFlow.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;

            _btnMute.FlatStyle = FlatStyle.Flat;
            _btnMute.Size = new Size(92, 34);
            _btnMute.Location = new Point(Width - 106, 7);
            _btnMute.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnMute.Cursor = Cursors.Hand;
            _btnMute.FlatAppearance.BorderSize = 0;
            _btnMute.Click += (_, _) => ToggleSystemMute();

            _taskbar.Controls.AddRange(new Control[] { btnStart, btnRefresh, btnStore, _runningAppsFlow, _btnMute });
            Controls.Add(_taskbar);
        }

        private void BuildStartMenu()
        {
            _startMenu.Size = new Size(330, 390);
            _startMenu.BackColor = Color.White;
            _startMenu.BorderStyle = BorderStyle.FixedSingle;
            _startMenu.Visible = false;

            int y = 12;
            void AddMenuBtn(string text, Action onClick)
            {
                var b = new Button
                {
                    Text = text,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(248, 250, 252),
                    ForeColor = _inkPrimary,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(10, 0, 0, 0),
                    Size = new Size(302, 38),
                    Location = new Point(12, y),
                    Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += (_, _) =>
                {
                    _startMenu.Visible = false;
                    onClick();
                };
                _startMenu.Controls.Add(b);
                y += 44;
            }

            AddMenuBtn("🛒 Sklep z repozytorium GitHub", () => _ = OpenGitHubRepoStoreDialogAsync());
            AddMenuBtn("👤 Użytkownicy, hasła (.txt) i foldery", OpenUsersAndPasswordsDialog);
            AddMenuBtn("🔒 Zablokuj ekran (Lock Screen)", ShowLockScreen);
            AddMenuBtn("⚙️ Ustawienia (Czcionka, RAW, Turso)", OpenSettingsDialog);
            AddMenuBtn("📂 Otwórz aktywny folder src_repo", () =>
            {
                string p = GetActiveRepoPath();
                Directory.CreateDirectory(p);
                Process.Start("explorer.exe", p);
            });
            AddMenuBtn("📋 Pokaż wszystkie logi", OpenFullLogsDialog);
            AddMenuBtn("⏻ Wyjdź z SHARK OS X", Close);

            Controls.Add(_startMenu);
            _startMenu.BringToFront();
        }

        private void ToggleStartMenu()
        {
            if (_startMenu.Visible)
            {
                _startMenu.Visible = false;
                return;
            }
            _startMenu.Location = new Point(12, ClientSize.Height - _taskbar.Height - _startMenu.Height - 8);
            _startMenu.Visible = true;
            _startMenu.BringToFront();
        }

        private void UpdateClock()
        {
            _topClockLabel.Text = DateTime.Now.ToString("ddd. d MMM  HH:mm:ss");
        }

        // ================= EKRAN BLOKADY + UŻYTKOWNICY + HASŁA W TXT =================
        private void BuildLockScreen()
        {
            _lockScreen.Dock = DockStyle.Fill;
            _lockScreen.BackColor = Color.FromArgb(15, 23, 42);
            _lockScreen.Visible = false;

            var card = new Panel
            {
                Size = new Size(440, 290),
                BackColor = Color.FromArgb(30, 41, 59)
            };

            void CenterCard()
            {
                card.Location = new Point(
                    Math.Max(0, (_lockScreen.Width - card.Width) / 2),
                    Math.Max(0, (_lockScreen.Height - card.Height) / 2)
                );
            }
            _lockScreen.Resize += (_, _) => CenterCard();

            var lblLockTitle = new Label
            {
                Text = "🔒 SHARK OS X — EKRAN BLOKADY",
                Location = new Point(24, 22),
                Size = new Size(390, 28),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold)
            };

            var lblUser = new Label
            {
                Text = "Użytkownik:",
                Location = new Point(24, 66),
                Size = new Size(120, 22),
                ForeColor = Color.FromArgb(203, 213, 225)
            };

            _lockUserCombo.Location = new Point(24, 90);
            _lockUserCombo.Size = new Size(390, 28);
            _lockUserCombo.DropDownStyle = ComboBoxStyle.DropDownList;

            var lblPass = new Label
            {
                Text = "Hasło (opcjonalne — puste jeśli brak w password.txt):",
                Location = new Point(24, 128),
                Size = new Size(390, 22),
                ForeColor = Color.FromArgb(203, 213, 225)
            };

            _lockPassInput.Location = new Point(24, 152);
            _lockPassInput.Size = new Size(390, 28);
            _lockPassInput.UseSystemPasswordChar = true;

            _lockStatusLabel.Location = new Point(24, 188);
            _lockStatusLabel.Size = new Size(390, 24);
            _lockStatusLabel.ForeColor = Color.FromArgb(251, 191, 36);
            _lockStatusLabel.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);

            var btnUnlock = new Button
            {
                Text = "🔓 Odblokuj / Zaloguj",
                Location = new Point(24, 222),
                Size = new Size(390, 38),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnUnlock.FlatAppearance.BorderSize = 0;

            void TryUnlock()
            {
                string selectedUser = _lockUserCombo.SelectedItem?.ToString() ?? "Admin";
                string? expectedPass = ReadUserPasswordTxt(selectedUser);

                if (expectedPass != null && _lockPassInput.Text != expectedPass)
                {
                    _lockStatusLabel.Text = "Nieprawidłowe hasło dla wybranego użytkownika!";
                    LogTop($"Nieudana próba logowania na użytkownika '{selectedUser}'.");
                    return;
                }

                _cfg.CurrentUser = selectedUser;
                SaveLocalConfig();
                UpdateUserBadge();
                ScanRepoAndLayoutItems();

                _lockPassInput.Clear();
                _lockStatusLabel.Text = string.Empty;
                _lockScreen.Visible = false;
                LogTop($"Zalogowano jako '{_cfg.CurrentUser}'.");
            }

            btnUnlock.Click += (_, _) => TryUnlock();
            _lockPassInput.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { TryUnlock(); e.SuppressKeyPress = true; }
            };

            card.Controls.AddRange(new Control[]
            {
                lblLockTitle, lblUser, _lockUserCombo, lblPass, _lockPassInput, _lockStatusLabel, btnUnlock
            });
            _lockScreen.Controls.Add(card);
            Controls.Add(_lockScreen);
        }

        private void ShowLockScreen()
        {
            _lockUserCombo.Items.Clear();
            foreach (var u in _cfg.Users)
                _lockUserCombo.Items.Add(u);

            int idx = _cfg.Users.FindIndex(u => u.Equals(_cfg.CurrentUser, StringComparison.OrdinalIgnoreCase));
            _lockUserCombo.SelectedIndex = idx >= 0 ? idx : 0;
            _lockPassInput.Clear();
            _lockStatusLabel.Text = string.Empty;

            _lockScreen.Visible = true;
            _lockScreen.BringToFront();
            _lockPassInput.Focus();
            LogTop("Ekran blokady aktywny.");
        }

        private void OpenUsersAndPasswordsDialog()
        {
            EnsureUserDirectoriesExist();

            using var dlg = new Form
            {
                Text = "SHARK OS X // Użytkownicy, foldery i hasła (.txt)",
                Size = new Size(740, 470),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(248, 250, 252)
            };

            var lstUsers = new ListBox
            {
                Location = new Point(16, 18),
                Size = new Size(210, 320),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };

            var lblUserDetails = new Label
            {
                Location = new Point(244, 18),
                Size = new Size(465, 95),
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 9f)
            };

            var lblPassSet = new Label
            {
                Text = "Hasło (opcjonalne — zapisywane w password.txt):",
                Location = new Point(244, 122),
                Size = new Size(465, 22)
            };

            var txtNewPass = new TextBox
            {
                Location = new Point(244, 146),
                Size = new Size(310, 28)
            };

            var btnSavePassTxt = new Button
            {
                Text = "💾 Zapisz w .txt",
                Location = new Point(562, 145),
                Size = new Size(146, 30),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var btnResetPassTxt = new Button
            {
                Text = "🗑️ Usuń / Resetuj hasło (.txt)",
                Location = new Point(244, 186),
                Size = new Size(220, 34),
                BackColor = _warnAmber,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var btnOpenUserFolder = new Button
            {
                Text = "📂 Otwórz folder użytkownika",
                Location = new Point(472, 186),
                Size = new Size(236, 34),
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = _inkPrimary,
                FlatStyle = FlatStyle.Flat
            };

            var txtAddUser = new TextBox
            {
                PlaceholderText = "Nowy użytkownik...",
                Location = new Point(244, 248),
                Size = new Size(310, 28)
            };

            var btnAddUser = new Button
            {
                Text = "➕ Dodaj użytkownika",
                Location = new Point(562, 247),
                Size = new Size(146, 30),
                BackColor = _trustGreen,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var btnSwitchUser = new Button
            {
                Text = "✔ Przełącz na wybranego użytkownika",
                Location = new Point(244, 296),
                Size = new Size(464, 42),
                BackColor = Color.FromArgb(15, 23, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };

            void ReloadList()
            {
                lstUsers.Items.Clear();
                foreach (var u in _cfg.Users)
                    lstUsers.Items.Add(u);
                if (lstUsers.Items.Count > 0)
                    lstUsers.SelectedIndex = 0;
            }

            void RefreshSelectedDetails()
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u)) return;

                if (u.Equals("Admin", StringComparison.OrdinalIgnoreCase))
                {
                    lblUserDetails.Text =
                        "Konto: Admin (Współdzielone)\n" +
                        $"Folder repozytorium: {_sharedRepoPath}\n" +
                        "Brak osobnego password.txt (konto wspólne/admin).";
                    txtNewPass.Enabled = false;
                    btnSavePassTxt.Enabled = false;
                    btnResetPassTxt.Enabled = false;
                    txtNewPass.Text = string.Empty;
                }
                else
                {
                    string folder = GetUserFolderPath(u);
                    string passFile = GetUserPasswordTxtPath(u);
                    string? currentPass = ReadUserPasswordTxt(u);
                    lblUserDetails.Text =
                        $"Użytkownik: {u}\n" +
                        $"Folder: {folder}\n" +
                        $"Plik hasła: {passFile}\n" +
                        $"Status hasła: {(currentPass == null ? "BRAK (logowanie bez hasła)" : "USTAWIONE")}";
                    txtNewPass.Enabled = true;
                    btnSavePassTxt.Enabled = true;
                    btnResetPassTxt.Enabled = true;
                    txtNewPass.Text = currentPass ?? string.Empty;
                }
            }

            lstUsers.SelectedIndexChanged += (_, _) => RefreshSelectedDetails();

            btnSavePassTxt.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u) || u.Equals("Admin", StringComparison.OrdinalIgnoreCase)) return;
                EnsureUserDirectoriesExist();
                string passFile = GetUserPasswordTxtPath(u);
                File.WriteAllText(passFile, txtNewPass.Text, Encoding.UTF8);
                LogTop($"Zapisano hasło w '{passFile}'.");
                RefreshSelectedDetails();
            };

            // Reset / usunięcie hasła (czyści/usuwa password.txt w folderze użytkownika)
            btnResetPassTxt.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u) || u.Equals("Admin", StringComparison.OrdinalIgnoreCase)) return;
                string passFile = GetUserPasswordTxtPath(u);
                if (File.Exists(passFile))
                    File.Delete(passFile);
                File.WriteAllText(passFile, string.Empty, Encoding.UTF8);
                txtNewPass.Text = string.Empty;
                LogTop($"Zresetowano hasło dla użytkownika '{u}' ({passFile}).");
                RefreshSelectedDetails();
            };

            btnOpenUserFolder.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u)) return;
                string target = u.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                    ? _sharedRepoPath
                    : GetUserFolderPath(u);
                Directory.CreateDirectory(target);
                Process.Start("explorer.exe", target);
            };

            btnAddUser.Click += (_, _) =>
            {
                string clean = SanitizeName(txtAddUser.Text);
                if (string.IsNullOrWhiteSpace(clean)) return;
                if (!_cfg.Users.Contains(clean, StringComparer.OrdinalIgnoreCase))
                {
                    _cfg.Users.Add(clean);
                    SaveLocalConfig();
                    EnsureUserDirectoriesExist();
                    ReloadList();
                    LogTop($"Dodano użytkownika '{clean}' z własnym folderem w {_usersRootPath}.");
                }
                txtAddUser.Clear();
            };

            btnSwitchUser.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u)) return;
                string? expectedPass = ReadUserPasswordTxt(u);
                if (expectedPass != null)
                {
                    MessageBox.Show($"Użytkownik '{u}' ma ustawione hasło w password.txt. Użyj ekranu blokady, aby się zalogować.", "SHARK OS X");
                    return;
                }
                _cfg.CurrentUser = u;
                SaveLocalConfig();
                UpdateUserBadge();
                ScanRepoAndLayoutItems();
                LogTop($"Przełączono na użytkownika '{_cfg.CurrentUser}'.");
                dlg.Close();
            };

            dlg.Controls.AddRange(new Control[]
            {
                lstUsers, lblUserDetails, lblPassSet, txtNewPass, btnSavePassTxt,
                btnResetPassTxt, btnOpenUserFolder, txtAddUser, btnAddUser, btnSwitchUser
            });

            ReloadList();
            dlg.ShowDialog(this);
        }

        // ================= USTAWIENIA (CZCIONKA, RAW URLS, TURSO) =================
        private void OpenSettingsDialog()
        {
            using var dlg = new Form
            {
                Text = "SHARK OS X // Ustawienia (Czcionka, GitHub RAW, Turso)",
                Size = new Size(660, 540),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = Color.FromArgb(248, 250, 252)
            };

            int y = 14;
            TextBox AddField(string label, string val)
            {
                dlg.Controls.Add(new Label { Text = label, Location = new Point(16, y + 3), Size = new Size(165, 22) });
                var tb = new TextBox { Text = val, Location = new Point(186, y), Size = new Size(440, 26) };
                dlg.Controls.Add(tb);
                y += 34;
                return tb;
            }

            var txtOsLogo = AddField("Logo OS (RAW):", _cfg.OsLogoRawUrl);
            var txtStoreLogo = AddField("Logo Sklepu (RAW):", _cfg.StoreLogoRawUrl);
            var txtAvi = AddField("Tapeta AVI (RAW):", _cfg.WallpaperAviRawUrl);
            var txtFontRaw = AddField("Czcionka TTF (RAW):", _cfg.FontRawUrl);
            var txtStoreApi = AddField("GitHub Contents API:", _cfg.StoreContentsApiUrl);
            var txtStoreRawBase = AddField("GitHub RAW Base:", _cfg.StoreRawBaseUrl);
            var txtTursoUrl = AddField("Turso URL:", _cfg.TursoUrl);
            var txtTursoToken = AddField("Turso Auth Token:", _cfg.TursoAuthToken);

            dlg.Controls.Add(new Label { Text = "Czcionka:", Location = new Point(16, y + 4), Size = new Size(165, 22) });
            var cmbFont = new ComboBox
            {
                Location = new Point(186, y),
                Size = new Size(270, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cmbFont.Items.Add("GitHubDefault");
            foreach (var ff in FontFamily.Families.Take(60))
                cmbFont.Items.Add(ff.Name);
            if (!cmbFont.Items.Contains(_cfg.SelectedFontName))
                cmbFont.Items.Add(_cfg.SelectedFontName);
            cmbFont.SelectedItem = _cfg.SelectedFontName;

            var numSize = new NumericUpDown
            {
                Location = new Point(466, y),
                Size = new Size(80, 26),
                DecimalPlaces = 1,
                Increment = 0.5M,
                Minimum = 7M,
                Maximum = 24M,
                Value = (decimal)Math.Clamp(_cfg.FontSize, 7f, 24f)
            };

            var btnPickFont = new Button
            {
                Text = "Wybierz...",
                Location = new Point(552, y - 1),
                Size = new Size(74, 28)
            };
            btnPickFont.Click += (_, _) =>
            {
                using var fd = new FontDialog { Font = CreateActiveFont() };
                if (fd.ShowDialog(dlg) == DialogResult.OK)
                {
                    if (!cmbFont.Items.Contains(fd.Font.Name))
                        cmbFont.Items.Add(fd.Font.Name);
                    cmbFont.SelectedItem = fd.Font.Name;
                    numSize.Value = (decimal)Math.Clamp(fd.Font.Size, 7f, 24f);
                }
            };
            dlg.Controls.AddRange(new Control[] { cmbFont, numSize, btnPickFont });
            y += 44;

            var btnSaveAndReload = new Button
            {
                Text = "💾 Zapisz i pobierz zasoby z GitHub RAW",
                Location = new Point(186, y),
                Size = new Size(440, 38),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };
            btnSaveAndReload.Click += async (_, _) =>
            {
                _cfg.OsLogoRawUrl = txtOsLogo.Text.Trim();
                _cfg.StoreLogoRawUrl = txtStoreLogo.Text.Trim();
                _cfg.WallpaperAviRawUrl = txtAvi.Text.Trim();
                _cfg.FontRawUrl = txtFontRaw.Text.Trim();
                _cfg.StoreContentsApiUrl = txtStoreApi.Text.Trim();
                _cfg.StoreRawBaseUrl = txtStoreRawBase.Text.Trim();
                _cfg.TursoUrl = txtTursoUrl.Text.Trim();
                _cfg.TursoAuthToken = txtTursoToken.Text.Trim();
                _cfg.SelectedFontName = cmbFont.SelectedItem?.ToString() ?? "GitHubDefault";
                _cfg.FontSize = (float)numSize.Value;

                SaveLocalConfig();
                ApplyActiveFont();
                LogTop("Zapisano ustawienia. Pobieranie zasobów...");
                await LoadGitHubAssetsAsync();
                if (!string.IsNullOrWhiteSpace(_cfg.TursoUrl) && !string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
                {
                    await RefreshTrustedKeysFromTursoAsync(showErrors: false);
                    ScanRepoAndLayoutItems();
                }
                dlg.Close();
            };

            dlg.Controls.Add(btnSaveAndReload);
            dlg.ShowDialog(this);
        }

        // ================= DŹWIĘK SYSTEMOWY =================
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private void ToggleSystemMute()
        {
            keybd_event(VK_VOLUME_MUTE, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(VK_VOLUME_MUTE, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
            _cfg.IsMuted = !_cfg.IsMuted;
            SaveLocalConfig();
            UpdateMuteButtonAppearance();
            LogTop(_cfg.IsMuted ? "Wyciszono dźwięk systemowy." : "Włączono dźwięk systemowy.");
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
                _btnMute.BackColor = Color.FromArgb(226, 232, 240);
                _btnMute.ForeColor = _inkPrimary;
            }
        }

        // ================= RYSOWANIE PULPITU, TAPETY AVI, LOGO ORAZ KAFELKÓW =================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle desktopRect = new Rectangle(
                0,
                _topLogBanner.Height + _topBar.Height,
                ClientSize.Width,
                Math.Max(100, ClientSize.Height - _topLogBanner.Height - _topBar.Height - _taskbar.Height)
            );

            using (var grad = new LinearGradientBrush(desktopRect, _bgTop, _bgBottom, LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(grad, desktopRect);
            }

            // Ruchoma warstwa tapety AVI / animacji tła
            if (!string.IsNullOrWhiteSpace(_localAviPath) && File.Exists(_localAviPath))
            {
                float waveX = (float)(Math.Sin(_aviFrameTick * 0.06) * 40);
                using var pen = new Pen(Color.FromArgb(45, 56, 189, 248), 2f);
                for (int i = 0; i < 6; i++)
                {
                    int yLine = desktopRect.Top + 60 + i * 110 + (int)(Math.Cos(_aviFrameTick * 0.04 + i) * 14);
                    g.DrawLine(pen, desktopRect.Left + waveX, yLine, desktopRect.Right + waveX, yLine + 24);
                }
            }

            // Logo SHARK OS X z GitHub RAW w prawym górnym rogu pulpitu
            if (_githubLogoImage != null)
            {
                int logoSize = 92;
                int lx = desktopRect.Right - logoSize - 24;
                int ly = desktopRect.Top + 18;
                g.DrawImage(_githubLogoImage, new Rectangle(lx, ly, logoSize, logoSize));
            }

            using var titleFont = CreateActiveFont(11f, FontStyle.Bold);
            using var subFont = CreateActiveFont(8.5f, FontStyle.Regular);
            using var badgeFont = CreateActiveFont(7.8f, FontStyle.Bold);

            foreach (var item in _items)
            {
                Rectangle r = item.Bounds;
                if (r.Bottom < desktopRect.Top || r.Top > desktopRect.Bottom) continue;

                using var fillBrush = new SolidBrush(_cardFill);
                using var borderPen = new Pen(_cardBorder, 1.2f);
                g.FillRectangle(fillBrush, r);
                g.DrawRectangle(borderPen, r);

                Rectangle iconBox = new Rectangle(r.X + 26, r.Y + 10, 56, 52);
                if (item.CustomIcon != null)
                {
                    g.DrawImage(item.CustomIcon, iconBox);
                }
                else
                {
                    Color iconCol = item.IsPackage ? _accentBlue : Color.FromArgb(14, 165, 233);
                    using var ib = new SolidBrush(iconCol);
                    g.FillRectangle(ib, iconBox);
                    using var itxt = new Font("Segoe UI", 9f, FontStyle.Bold);
                    g.DrawString(item.IsPackage ? "PLLP" : "CS", itxt, Brushes.White, iconBox.X + 9, iconBox.Y + 16);
                }

                using var nameBrush = new SolidBrush(_inkPrimary);
                var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(item.Title, titleFont, nameBrush, new Rectangle(r.X + 4, r.Y + 65, r.Width - 8, 22), sf);

                string tagText = item.IsPackage
                    ? (item.IsTrusted ? $"✓ {item.TrustedAuthorName}" : "⚠ Nieznany")
                    : "Skrypt .cs";
                Color tagCol = item.IsPackage ? (item.IsTrusted ? _trustGreen : _warnAmber) : _inkMuted;
                using var tagBrush = new SolidBrush(tagCol);
                g.DrawString(tagText, badgeFont, tagBrush, new Rectangle(r.X + 4, r.Y + 86, r.Width - 8, 18), sf);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_lockScreen.Visible) return;
            if (_startMenu.Visible && !_startMenu.Bounds.Contains(e.Location))
                _startMenu.Visible = false;

            if (e.Button == MouseButtons.Left)
            {
                _mouseDownLocation = e.Location;
                _isDragging = false;
                var hit = _items.LastOrDefault(it => it.Bounds.Contains(e.Location));
                if (hit != null)
                {
                    _draggingItem = hit;
                    _dragOffset = new Point(e.Location.X - hit.Bounds.X, e.Location.Y - hit.Bounds.Y);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingItem != null && e.Button == MouseButtons.Left)
            {
                if (!_isDragging && (Math.Abs(e.X - _mouseDownLocation.X) > 5 || Math.Abs(e.Y - _mouseDownLocation.Y) > 5))
                    _isDragging = true;

                if (_isDragging)
                {
                    _draggingItem.Bounds = new Rectangle(
                        e.X - _dragOffset.X,
                        e.Y - _dragOffset.Y,
                        _draggingItem.Bounds.Width,
                        _draggingItem.Bounds.Height
                    );
                    Invalidate();
                }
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
            if (_lockScreen.Visible) return;
            if (e.Button != MouseButtons.Left) return;

            var hit = _items.LastOrDefault(it => it.Bounds.Contains(e.Location));
            if (hit != null)
            {
                _ = LaunchAppInsidePullPitAsync(hit);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_lockScreen.Visible) return;
            _scrollOffsetY = Math.Max(0, _scrollOffsetY - (e.Delta / 3));
            LayoutDesktopIcons();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutDesktopIcons();
            Invalidate();
        }

        // ================= OSADZANIE OKIEN WEWNĄTRZ PULL-PIT =================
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

        private EmbeddedWindowSession CreateEmbeddedWindowSession(string title)
        {
            int topOffset = _topLogBanner.Height + _topBar.Height + 18;
            int idx = _runningApps.Count % 6;

            var frame = new Panel
            {
                Size = new Size(840, 540),
                Location = new Point(40 + idx * 28, topOffset + idx * 24),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                BackColor = Color.FromArgb(30, 41, 59)
            };

            var lblTitle = new Label
            {
                Text = title,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(10, 7),
                AutoSize = true
            };

            var btnClose = new Button
            {
                Text = "✕",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(220, 38, 38),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Size = new Size(28, 22),
                Location = new Point(frame.Width - 36, 5),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0;

            var host = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };

            titleBar.Controls.AddRange(new Control[] { lblTitle, btnClose });
            frame.Controls.Add(host);
            frame.Controls.Add(titleBar);

            var session = new EmbeddedWindowSession
            {
                Title = title,
                FramePanel = frame,
                HostArea = host
            };

            btnClose.Click += (_, _) => CloseEmbeddedSession(session, killProcess: true);

            var taskBtn = new Button
            {
                Text = title,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = _inkPrimary,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Size = new Size(140, 32),
                Margin = new Padding(0, 0, 6, 0),
                Cursor = Cursors.Hand
            };
            taskBtn.FlatAppearance.BorderSize = 0;
            taskBtn.Click += (_, _) =>
            {
                frame.Visible = true;
                frame.BringToFront();
            };

            session.TaskbarButton = taskBtn;
            _runningApps.Add(session);
            _runningAppsFlow.Controls.Add(taskBtn);

            Controls.Add(frame);
            frame.BringToFront();
            return session;
        }

        private void CloseEmbeddedSession(EmbeddedWindowSession session, bool killProcess)
        {
            if (killProcess)
            {
                try
                {
                    if (session.Process != null && !session.Process.HasExited)
                        session.Process.Kill(entireProcessTree: true);
                }
                catch { }
            }

            _runningApps.Remove(session);
            if (!session.TaskbarButton.IsDisposed)
                _runningAppsFlow.Controls.Remove(session.TaskbarButton);
            if (!session.FramePanel.IsDisposed)
                Controls.Remove(session.FramePanel);

            session.TaskbarButton.Dispose();
            session.FramePanel.Dispose();
        }

        private async Task LaunchAppInsidePullPitAsync(DesktopAppItem item)
        {
            EmbeddedWindowSession? session = null;
            try
            {
                if (item.IsPackage && !item.IsTrusted)
                {
                    string keyInfo = string.IsNullOrWhiteSpace(item.AuthorKey) ? "(brak .keypullozetext)" : item.AuthorKey;
                    var res = MessageBox.Show(
                        $"Paczka '{item.Title}' nie ma klucza uznanego w bazie Turso.\nKlucz: {keyInfo}\n\nUruchomić mimo to?",
                        "SHARK OS X Gatekeeper",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning
                    );
                    if (res != DialogResult.Yes) return;
                }

                string safeName = new string(item.Title.Where(char.IsLetterOrDigit).ToArray());
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "App";

                string buildRoot = Path.Combine(Path.GetTempPath(), "SharkOSX_PullPit_Run", $"{safeName}_{Guid.NewGuid():N}");
                Directory.CreateDirectory(buildRoot);

                string csprojPath = Path.Combine(buildRoot, $"{safeName}.csproj");
                string targetProgramCs = Path.Combine(buildRoot, "Program.cs");

                File.WriteAllText(
                    csprojPath,
                    "<Project Sdk=\"Microsoft.NET.Sdk\">\n" +
                    "  <PropertyGroup>\n" +
                    "    <OutputType>WinExe</OutputType>\n" +
                    "    <TargetFramework>net10.0-windows</TargetFramework>\n" +
                    "    <UseWindowsForms>true</UseWindowsForms>\n" +
                    "    <ImplicitUsings>enable</ImplicitUsings>\n" +
                    "    <Nullable>enable</Nullable>\n" +
                    "  </PropertyGroup>\n" +
                    "</Project>\n"
                );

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
                        throw new InvalidOperationException("Brak folderu 'app/script/mainscript' w paczce.");

                    var mainCs = Directory.GetFiles(mainScriptDir, "*.cs").FirstOrDefault()
                        ?? throw new InvalidOperationException("Brak pliku .cs w 'app/script/mainscript'.");

                    File.Copy(mainCs, targetProgramCs, overwrite: true);

                    if (Directory.Exists(scriptsDir))
                    {
                        foreach (var extra in Directory.GetFiles(scriptsDir, "*.*", SearchOption.AllDirectories))
                        {
                            string destName = Path.GetFileName(extra);
                            if (!destName.Equals("Program.cs", StringComparison.OrdinalIgnoreCase))
                                File.Copy(extra, Path.Combine(buildRoot, destName), overwrite: true);
                        }
                    }
                }

                session = CreateEmbeddedWindowSession(item.Title);
                var loadingLabel = new Label
                {
                    Text = $"Kompilowanie '{item.Title}' (.NET 10)...",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = _inkMuted,
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold)
                };
                session.HostArea.Controls.Add(loadingLabel);

                LogTop($"Kompilacja '{item.Title}'...");
                var buildProc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "dotnet",
                        Arguments = $"build \"{csprojPath}\" --nologo",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8,
                        WorkingDirectory = buildRoot
                    }
                };

                buildProc.Start();
                Task<string> outTask = buildProc.StandardOutput.ReadToEndAsync();
                Task<string> errTask = buildProc.StandardError.ReadToEndAsync();
                await buildProc.WaitForExitAsync();

                string buildOut = await outTask;
                string buildErr = await errTask;

                if (buildProc.ExitCode != 0)
                {
                    CloseEmbeddedSession(session, killProcess: false);
                    string details = (buildOut + "\n" + buildErr).Trim();
                    LogTop($"Błąd kompilacji '{item.Title}'.");
                    MessageBox.Show($"Błąd kompilacji '{item.Title}':\n\n{details}", "SHARK OS X // Błąd kompilacji", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                string exePath = Path.Combine(buildRoot, "bin", "Debug", "net10.0-windows", $"{safeName}.exe");
                if (!File.Exists(exePath))
                {
                    exePath = Directory.GetFiles(Path.Combine(buildRoot, "bin"), $"{safeName}.exe", SearchOption.AllDirectories)
                        .FirstOrDefault() ?? throw new FileNotFoundException($"Nie znaleziono {safeName}.exe");
                }

                var appProc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = exePath,
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(exePath) ?? buildRoot
                    },
                    EnableRaisingEvents = true
                };

                session.Process = appProc;
                appProc.Exited += (_, _) =>
                {
                    if (!IsDisposed)
                        BeginInvoke(new Action(() => CloseEmbeddedSession(session, killProcess: false)));
                };

                appProc.Start();

                IntPtr childHwnd = IntPtr.Zero;
                for (int i = 0; i < 200; i++)
                {
                    if (appProc.HasExited)
                    {
                        CloseEmbeddedSession(session, killProcess: false);
                        return;
                    }
                    appProc.Refresh();
                    if (appProc.MainWindowHandle != IntPtr.Zero)
                    {
                        childHwnd = appProc.MainWindowHandle;
                        break;
                    }
                    await Task.Delay(50);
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

                    LogTop($"Uruchomiono '{item.Title}' wewnątrz SHARK OS X.");
                }
                else
                {
                    CloseEmbeddedSession(session, killProcess: true);
                    LogTop($"Timeout okna dla '{item.Title}'.");
                }
            }
            catch (Exception ex)
            {
                if (session != null)
                    CloseEmbeddedSession(session, killProcess: true);
                LogTop($"Błąd uruchamiania '{item.Title}': {ex.Message}");
                MessageBox.Show($"Błąd uruchamiania '{item.Title}':\n{ex.Message}", "SHARK OS X // Błąd", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SharkOSXForm());
        }
    }
}
