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
    public const string WallpaperRawUrl = "https://github.com/fortunanikodem00-a11y/sharkos/raw/refs/heads/content-load/shark-os.avi";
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
        public string WallpaperRawUrl { get; set; } = SharkRawLinks.WallpaperRawUrl;
        public string LocalWallpaperPath { get; set; } = string.Empty;

        public string FontRawUrl { get; set; } = SharkRawLinks.FontTtfRawUrl;
        public string LocalFontFilePath { get; set; } = string.Empty;
        public string SelectedFontName { get; set; } = "GitHubDefault";
        public float FontSize { get; set; } = 9.5f;

        public string StoreContentsApiUrl { get; set; } = SharkRawLinks.StoreGitHubContentsApiUrl;
        public string StoreRawBaseUrl { get; set; } = SharkRawLinks.StoreGitHubRawBaseUrl;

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
        private readonly string _layoutCfgPath;

        private LocalConfigModel _cfg = new();
        private Dictionary<string, string> _trustedKeysCache = new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, Point> _savedIconPositions = new(StringComparer.OrdinalIgnoreCase);

        private readonly List<DesktopAppItem> _items = new();
        private readonly List<EmbeddedWindowSession> _runningApps = new();
        private readonly List<string> _topLogs = new();

        private readonly System.Windows.Forms.Timer _clockTimer = new();

        // Koncepcyjny Win 12 UI: pływająca górna wyspa i pływający dolny dock
        private readonly Panel _topIsland = new();
        private readonly Label _topLogLabel = new();
        private readonly Label _userBadgeLabel = new();
        private readonly Label _topClockLabel = new();
        private readonly Button _btnMute = new();
        private readonly Button _btnLockTop = new();

        private readonly Panel _bottomDock = new();
        private readonly FlowLayoutPanel _runningAppsFlow = new();
        private readonly Panel _startMenu = new();

        // Host dla ruchomej tapety .AVI (MCI)
        private readonly Panel _aviVideoHost = new();
        private bool _isAviPlaying = false;
        private Image? _staticOrGifWallpaperImage;

        // Ekran blokady
        private readonly Panel _lockScreen = new();
        private readonly ComboBox _lockUserCombo = new();
        private readonly TextBox _lockPassInput = new();
        private readonly Label _lockStatusLabel = new();

        // Czcionki i logo
        private readonly PrivateFontCollection _customFontCollection = new();
        private FontFamily? _customFontFamily;
        private Image? _githubOsLogoImage;
        private Image? _githubStoreLogoImage;

        private int _scrollOffsetY = 0;
        private DesktopAppItem? _draggingItem = null;
        private Point _dragOffset = Point.Empty;
        private Point _mouseDownLocation = Point.Empty;
        private bool _isDragging = false;
        private DesktopAppItem? _hoveredItem = null;

        // Paleta kolorów Win 12 Concept (Dark Glass / Mica)
        private readonly Color _bgDeep = Color.FromArgb(11, 15, 25);
        private readonly Color _bgMid = Color.FromArgb(20, 29, 48);
        private readonly Color _glassIsland = Color.FromArgb(24, 32, 48);
        private readonly Color _glassBorder = Color.FromArgb(56, 72, 102);
        private readonly Color _textLight = Color.FromArgb(241, 245, 249);
        private readonly Color _textMuted = Color.FromArgb(148, 163, 184);
        private readonly Color _accentBlue = Color.FromArgb(59, 130, 246);
        private readonly Color _trustGreen = Color.FromArgb(34, 197, 94);
        private readonly Color _warnAmber = Color.FromArgb(245, 158, 11);

        private const byte VK_VOLUME_MUTE = 0xAD;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_CHILD = 0x40000000;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_FRAMECHANGED = 0x0020;

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string command, StringBuilder? buffer, int bufferSize, IntPtr hwndCallback);

        public SharkOSXForm()
        {
            Text = "SHARK OS X // Win 12 Concept UI";
            Size = new Size(1360, 860);
            MinimumSize = new Size(1024, 640);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = _bgDeep;

            if (!_http.DefaultRequestHeaders.UserAgent.Any())
                _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SharkOSX", "2.0"));

            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _sharedRepoPath = Path.Combine(_baseDir, "src_repo");
            _usersRootPath = Path.Combine(_baseDir, "users");
            _assetsCachePath = Path.Combine(_baseDir, "github_assets");
            _localCfgPath = Path.Combine(_baseDir, "sharkosx_cfg.json");
            _layoutCfgPath = Path.Combine(_baseDir, "desktop_layout.json");

            Directory.CreateDirectory(_sharedRepoPath);
            Directory.CreateDirectory(_usersRootPath);
            Directory.CreateDirectory(_assetsCachePath);

            LoadLocalConfig();
            LoadSavedIconPositions();
            EnsureUserDirectoriesExist();

            // Ukryty host wideo AVI w tle
            _aviVideoHost.Visible = false;
            _aviVideoHost.Enabled = false;
            _aviVideoHost.Bounds = ClientRectangle;
            Controls.Add(_aviVideoHost);

          BuildWin12TopIsland();
            BuildWin12BottomDock();
            BuildStartMenu();
            BuildLockScreen();
            
            // Najpierw wczytaj lokalną zapisaną czcionkę i tapetę (jeśli użytkownik wybrał z dysku)
            LoadLocalFontIfConfigured();
            LoadLocalWallpaperIfConfigured();
            ApplyFontToAllControls(this);

            UpdateMuteButtonAppearance();
            UpdateUserBadge();
            ScanRepoAndLayoutItems();
            LayoutWin12Chrome();

            _clockTimer.Interval = 1000;
            _clockTimer.Tick += (_, _) => UpdateClock();
            _clockTimer.Start();
            UpdateClock();

            LogTop("SHARK OS X (Win 12 UI) gotowy. Ładowanie zasobów z GitHub RAW...");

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
                StopAviWallpaper();
                SaveLocalConfig();
                SaveIconPositions();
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

        // ================= POMOCNIK ZAOKRĄGLONYCH KSZTAŁTÓW (WIN 12 GLASS) =================
        private static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (rect.Width < d) d = rect.Width;
            if (rect.Height < d) d = rect.Height;

            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void ApplyRoundedRegion(Control ctrl, int radius)
        {
            if (ctrl.Width <= 0 || ctrl.Height <= 0) return;
            using var path = CreateRoundedPath(new Rectangle(0, 0, ctrl.Width, ctrl.Height), radius);
            ctrl.Region = new Region(path);
        }

        // ================= LOGI NA PŁYWAJĄCEJ WYSPIE =================
        private void LogTop(string message)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {message}";
            _topLogs.Insert(0, line);
            if (_topLogs.Count > 400) _topLogs.RemoveAt(_topLogs.Count - 1);

            if (IsDisposed) return;
            if (InvokeRequired)
                BeginInvoke(new Action(() => _topLogLabel.Text = "● " + line));
            else
                _topLogLabel.Text = "● " + line;
        }

        private void OpenFullLogsDialog()
        {
            using var dlg = new Form
            {
                Text = "SHARK OS X // Logi systemowe",
                Size = new Size(860, 500),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgDeep
            };

            var txt = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                Dock = DockStyle.Fill,
                BackColor = _bgDeep,
                ForeColor = Color.FromArgb(125, 211, 252),
                BorderStyle = BorderStyle.None,
                Font = CreateActiveFont(9.5f),
                Text = string.Join(Environment.NewLine, _topLogs)
            };

            dlg.Controls.Add(txt);
            dlg.ShowDialog(this);
        }

        // ================= KONFIGURACJA, UŻYTKOWNICY I ZAPIS UKŁADU =================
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
            try
            {
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(_localCfgPath, JsonSerializer.Serialize(_cfg, opts), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                LogTop($"Błąd zapisu konfiguracji: {ex.Message}");
            }
        }

        private void LoadSavedIconPositions()
        {
            try
            {
                if (!File.Exists(_layoutCfgPath)) return;
                string json = File.ReadAllText(_layoutCfgPath, Encoding.UTF8);
                var raw = JsonSerializer.Deserialize<Dictionary<string, int[]>>(json);
                if (raw != null)
                {
                    _savedIconPositions = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in raw)
                    {
                        if (kv.Value.Length == 2)
                            _savedIconPositions[kv.Key] = new Point(kv.Value[0], kv.Value[1]);
                    }
                }
            }
            catch { }
        }

        private void SaveIconPositions()
        {
            try
            {
                foreach (var it in _items)
                {
                    string key = $"{_cfg.CurrentUser}:{Path.GetFileName(it.SourcePath)}";
                    _savedIconPositions[key] = new Point(it.Bounds.X, it.Bounds.Y + _scrollOffsetY);
                }

                var serializable = _savedIconPositions.ToDictionary(k => k.Key, v => new[] { v.Value.X, v.Value.Y });
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(_layoutCfgPath, JsonSerializer.Serialize(serializable, opts), Encoding.UTF8);
            }
            catch { }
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
            _userBadgeLabel.Text = $"👤 {_cfg.CurrentUser}";
        }

        // ================= TAPETA: AVI (RUCHOMA) + OBRAZ Z DYSKU LUB GITHUB RAW =================
        private void StopAviWallpaper()
        {
            if (!_isAviPlaying) return;
            try
            {
                mciSendString("stop shark_wp", null, 0, IntPtr.Zero);
                mciSendString("close shark_wp", null, 0, IntPtr.Zero);
            }
            catch { }
            _isAviPlaying = false;
            _aviVideoHost.Visible = false;
        }

        private void ApplyWallpaperFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            StopAviWallpaper();
            _staticOrGifWallpaperImage?.Dispose();
            _staticOrGifWallpaperImage = null;

            if (ext == ".avi")
            {
                try
                {
                    _aviVideoHost.Bounds = ClientRectangle;
                    _aviVideoHost.Visible = true;
                    _aviVideoHost.SendToBack();

                    string openCmd = $"open \"{filePath}\" type avivideo alias shark_wp parent {_aviVideoHost.Handle} style child";
                    int err = mciSendString(openCmd, null, 0, IntPtr.Zero);
                    if (err == 0)
                    {
                        mciSendString($"put shark_wp window at 0 0 {ClientSize.Width} {ClientSize.Height}", null, 0, IntPtr.Zero);
                        mciSendString("play shark_wp repeat", null, 0, IntPtr.Zero);
                        _isAviPlaying = true;
                        LogTop($"Uruchomiono ruchomą tapetę AVI: {Path.GetFileName(filePath)}");
                        return;
                    }
                    else
                    {
                        _aviVideoHost.Visible = false;
                        LogTop($"Kodek AVI zwrócił kod {err} — użyto tła Win 12.");
                    }
                }
                catch (Exception ex)
                {
                    _aviVideoHost.Visible = false;
                    LogTop($"Błąd uruchamiania AVI: {ex.Message}");
                }
            }
            else
            {
                try
                {
                    using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read);
                    using var img = Image.FromStream(fs);
                    _staticOrGifWallpaperImage = new Bitmap(img);
                    LogTop($"Załadowano tapetę: {Path.GetFileName(filePath)}");
                    Invalidate();
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd ładowania obrazu tapety: {ex.Message}");
                }
            }
        }

        private void LoadLocalWallpaperIfConfigured()
        {
            if (!string.IsNullOrWhiteSpace(_cfg.LocalWallpaperPath) && File.Exists(_cfg.LocalWallpaperPath))
            {
                ApplyWallpaperFromFile(_cfg.LocalWallpaperPath);
            }
        }

        // ================= CZCIONKA: Z DYSKU (.TTF/.OTF), Z GITHUB RAW LUB SYSTEMOWA =================
        private void LoadFontFromFile(string fontFilePath)
        {
            if (string.IsNullOrWhiteSpace(fontFilePath) || !File.Exists(fontFilePath)) return;
            try
            {
                _customFontCollection.AddFontFile(fontFilePath);
                var fam = _customFontCollection.Families.LastOrDefault();
                if (fam != null)
                {
                    _customFontFamily = fam;
                    _cfg.SelectedFontName = "CustomFileFont";
                    ApplyFontToAllControls(this);
                    LogTop($"Aktywowano czcionkę: {fam.Name}");
                }
            }
            catch (Exception ex)
            {
                LogTop($"Błąd ładowania czcionki '{Path.GetFileName(fontFilePath)}': {ex.Message}");
            }
        }

        private void LoadLocalFontIfConfigured()
        {
            if (!string.IsNullOrWhiteSpace(_cfg.LocalFontFilePath) && File.Exists(_cfg.LocalFontFilePath))
            {
                LoadFontFromFile(_cfg.LocalFontFilePath);
            }
        }

        private Font CreateActiveFont(float? customSize = null, FontStyle style = FontStyle.Regular)
        {
            float size = customSize ?? _cfg.FontSize;
            try
            {
                if ((_cfg.SelectedFontName.Equals("GitHubDefault", StringComparison.OrdinalIgnoreCase) ||
                     _cfg.SelectedFontName.Equals("CustomFileFont", StringComparison.OrdinalIgnoreCase)) &&
                    _customFontFamily != null)
                {
                    return new Font(_customFontFamily, size, style);
                }

                if (!string.IsNullOrWhiteSpace(_cfg.SelectedFontName) &&
                    !_cfg.SelectedFontName.Equals("GitHubDefault", StringComparison.OrdinalIgnoreCase) &&
                    !_cfg.SelectedFontName.Equals("CustomFileFont", StringComparison.OrdinalIgnoreCase))
                {
                    return new Font(_cfg.SelectedFontName, size, style);
                }
            }
            catch { }

            return new Font("Segoe UI", size, style);
        }

        private void ApplyFontToAllControls(Control root)
        {
            try
            {
                float currentSize = root.Font?.Size ?? _cfg.FontSize;
                FontStyle currentStyle = root.Font?.Style ?? FontStyle.Regular;
                root.Font = CreateActiveFont(currentSize, currentStyle);
            }
            catch { }

            foreach (Control child in root.Controls)
            {
                ApplyFontToAllControls(child);
            }
            Invalidate(true);
        }

        // ================= POBIERANIE ZASOBÓW Z GITHUB RAW =================
        private async Task<Image?> DownloadImageFromRawAsync(string url, string label)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            try
            {
                byte[] bytes = await _http.GetByteArrayAsync(url);
                using var ms = new MemoryStream(bytes);
                using var img = Image.FromStream(ms);
                LogTop($"Pobrano {label} z GitHub RAW.");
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

            // Pobierz tapetę z GitHub RAW tylko jeśli nie ustawiono lokalnej tapety z dysku
            if (string.IsNullOrWhiteSpace(_cfg.LocalWallpaperPath) && !string.IsNullOrWhiteSpace(_cfg.WallpaperRawUrl))
            {
                try
                {
                    byte[] wpBytes = await _http.GetByteArrayAsync(_cfg.WallpaperRawUrl);
                    string ext = Path.GetExtension(new Uri(_cfg.WallpaperRawUrl).AbsolutePath);
                    if (string.IsNullOrWhiteSpace(ext)) ext = ".avi";
                    string cachedWp = Path.Combine(_assetsCachePath, "github_wallpaper" + ext);
                    await File.WriteAllBytesAsync(cachedWp, wpBytes);
                    ApplyWallpaperFromFile(cachedWp);
                }
                catch (Exception ex)
                {
                    LogTop($"Tapeta RAW niedostępna ({ex.Message}).");
                }
            }

            // Pobierz czcionkę z GitHub RAW jeśli wybrano GitHubDefault i nie ma lokalnego pliku
            if (string.IsNullOrWhiteSpace(_cfg.LocalFontFilePath) && !string.IsNullOrWhiteSpace(_cfg.FontRawUrl))
            {
                try
                {
                    byte[] fontBytes = await _http.GetByteArrayAsync(_cfg.FontRawUrl);
                    string cachedFont = Path.Combine(_assetsCachePath, "GitHubFont.ttf");
                    await File.WriteAllBytesAsync(cachedFont, fontBytes);
                    LoadFontFromFile(cachedFont);
                }
                catch (Exception ex)
                {
                    LogTop($"Czcionka RAW niedostępna ({ex.Message}).");
                }
            }

            Invalidate();
        }

        // ================= WYBIERANIE PLIKÓW Z DYSKU I ZAPIS DO AKTYWNEGO REPO =================
        private void PickFilesFromDiskAndSave()
        {
            using var ofd = new OpenFileDialog
            {
                Title = "SHARK OS X // Wybierz aplikacje lub pliki z dysku",
                Filter = "Aplikacje i skrypty (*.cs;*.pllp;*.pullpit;*.txt;*.json)|*.cs;*.pllp;*.pullpit;*.txt;*.json|Wszystkie pliki (*.*)|*.*",
                Multiselect = true
            };

            if (ofd.ShowDialog(this) != DialogResult.OK || ofd.FileNames.Length == 0)
                return;

            string destRepo = GetActiveRepoPath();
            Directory.CreateDirectory(destRepo);

            int copied = 0;
            foreach (string src in ofd.FileNames)
            {
                try
                {
                    if (!File.Exists(src)) continue;
                    string name = Path.GetFileName(src);
                    string dest = Path.Combine(destRepo, name);
                    if (File.Exists(dest) && !Path.GetFullPath(src).Equals(Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                    {
                        dest = Path.Combine(destRepo, $"{Path.GetFileNameWithoutExtension(name)}_{DateTime.Now:HHmmss}{Path.GetExtension(name)}");
                    }
                    File.Copy(src, dest, overwrite: true);
                    copied++;
                    LogTop($"Zapisano z dysku: {Path.GetFileName(dest)}");
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd kopiowania '{src}': {ex.Message}");
                }
            }

            SaveLocalConfig();
            ScanRepoAndLayoutItems();
            if (copied > 0)
                MessageBox.Show($"Dodano {copied} plik(ów) do:\n{destRepo}", "SHARK OS X // Pliki zapisane");
        }

        // ================= SKLEP Z REPOZYTORIUM GITHUB + LOGO SKLEPU + IKONY W RAM =================
        private async Task OpenGitHubRepoStoreDialogAsync()
        {
            if (_githubStoreLogoImage == null && !string.IsNullOrWhiteSpace(_cfg.StoreLogoRawUrl))
                _githubStoreLogoImage = await DownloadImageFromRawAsync(_cfg.StoreLogoRawUrl, "logo sklepu");

            using var dlg = new Form
            {
                Text = "SHARK OS X // Sklep GitHub (ikony sprawdzane w RAM)",
                Size = new Size(820, 560),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgMid,
                ForeColor = _textLight
            };

            var pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 66,
                BackColor = _bgDeep
            };

            var picStoreLogo = new PictureBox
            {
                Size = new Size(46, 46),
                Location = new Point(14, 10),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = _githubStoreLogoImage
            };

            var lblStoreTitle = new Label
            {
                Text = "SKLEP SHARK OS X — Repozytorium GitHub RAW",
                Location = new Point(70, 12),
                Size = new Size(690, 22),
                ForeColor = _textLight,
                Font = CreateActiveFont(10.5f, FontStyle.Bold)
            };

            var lblStoreSub = new Label
            {
                Text = "Bezpośredni odczyt repozytorium · Podgląd ikon z paczek w pamięci RAM bez zapisu na dysk",
                Location = new Point(70, 35),
                Size = new Size(710, 20),
                ForeColor = _textMuted,
                Font = CreateActiveFont(8.5f)
            };
            pnlHeader.Controls.AddRange(new Control[] { picStoreLogo, lblStoreTitle, lblStoreSub });

            var lblApi = new Label { Text = "Contents API:", Location = new Point(16, 78), Size = new Size(110, 24), ForeColor = _textLight };
            var txtApiUrl = new TextBox { Text = _cfg.StoreContentsApiUrl, Location = new Point(130, 76), Size = new Size(520, 26), BackColor = _bgDeep, ForeColor = _textLight };

            var btnScanRepo = new Button
            {
                Text = "🔍 Czytaj GitHub",
                Location = new Point(658, 75),
                Size = new Size(134, 28),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            btnScanRepo.FlatAppearance.BorderSize = 0;

            var lblRawBase = new Label { Text = "RAW Base:", Location = new Point(16, 108), Size = new Size(110, 24), ForeColor = _textLight };
            var txtRawBase = new TextBox { Text = _cfg.StoreRawBaseUrl, Location = new Point(130, 106), Size = new Size(662, 26), BackColor = _bgDeep, ForeColor = _textLight };

            var lv = new ListView
            {
                Location = new Point(16, 140),
                Size = new Size(776, 286),
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = _bgDeep,
                ForeColor = _textLight
            };
            lv.Columns.Add("Plik w repozytorium", 260);
            lv.Columns.Add("Rozmiar (B)", 100);
            lv.Columns.Add("Ikona (RAM)", 160);
            lv.Columns.Add("RAW URL", 240);

            var picRamIcon = new PictureBox
            {
                Location = new Point(16, 438),
                Size = new Size(64, 64),
                BorderStyle = BorderStyle.FixedSingle,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = _bgDeep
            };

            var btnCheckIconRam = new Button
            {
                Text = "⚡ Sprawdź ikonę w RAM",
                Location = new Point(92, 450),
                Size = new Size(195, 40),
                BackColor = _warnAmber,
                ForeColor = Color.White,
                Font = CreateActiveFont(9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };
            btnCheckIconRam.FlatAppearance.BorderSize = 0;

            var btnInstallToRepo = new Button
            {
                Text = "⬇️ Pobierz i zapisz do src_repo",
                Location = new Point(298, 450),
                Size = new Size(235, 40),
                BackColor = _trustGreen,
                ForeColor = Color.White,
                Font = CreateActiveFont(9f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };
            btnInstallToRepo.FlatAppearance.BorderSize = 0;

            List<GitHubRepoFileEntry> repoEntries = new();
            Dictionary<string, byte[]> ramCache = new(StringComparer.OrdinalIgnoreCase);

            Image? ExtractIconInRam(byte[] zipBytes)
            {
                using var ms = new MemoryStream(zipBytes, writable: false);
                using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
                var iconEntry = zip.Entries.FirstOrDefault(e =>
                    (e.FullName.StartsWith("app/icon/", StringComparison.OrdinalIgnoreCase) ||
                     e.FullName.StartsWith("app\\icon\\", StringComparison.OrdinalIgnoreCase)) &&
                    e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

                if (iconEntry == null) return null;

                using var es = iconEntry.Open();
                using var imgMem = new MemoryStream();
                es.CopyTo(imgMem);
                imgMem.Position = 0;
                using var tmp = Image.FromStream(imgMem);
                return new Bitmap(tmp);
            }

            async Task FetchDirectoryAsync()
            {
                _cfg.StoreContentsApiUrl = txtApiUrl.Text.Trim();
                _cfg.StoreRawBaseUrl = txtRawBase.Text.Trim();
                SaveLocalConfig();

                lv.Items.Clear();
                repoEntries.Clear();

                try
                {
                    repoEntries = await FetchGitHubContentsApiAsync(_cfg.StoreContentsApiUrl, _cfg.StoreRawBaseUrl);
                    foreach (var entry in repoEntries)
                    {
                        string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                        var item = new ListViewItem(entry.Name);
                        item.SubItems.Add(entry.Size.ToString());
                        item.SubItems.Add(ext is ".pllp" or ".pullpit" ? "Gotowe (RAM)" : "Plik / skrypt");
                        item.SubItems.Add(entry.DownloadUrl);
                        item.Tag = entry;
                        lv.Items.Add(item);
                    }
                    LogTop($"Sklep GitHub: odczytano {repoEntries.Count} plików.");
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd GitHub Store: {ex.Message}");
                    MessageBox.Show($"Nie udało się odczytać repozytorium:\n{ex.Message}", "SHARK OS X // Sklep");
                }
            }

            btnScanRepo.Click += async (_, _) => await FetchDirectoryAsync();

            btnCheckIconRam.Click += async (_, _) =>
            {
                if (lv.SelectedItems.Count == 0) return;
                var sel = lv.SelectedItems[0];
                var entry = (GitHubRepoFileEntry)sel.Tag!;

                try
                {
                    if (!ramCache.TryGetValue(entry.DownloadUrl, out byte[]? bytes))
                    {
                        LogTop($"Pobieranie '{entry.Name}' do RAM...");
                        bytes = await _http.GetByteArrayAsync(entry.DownloadUrl);
                        ramCache[entry.DownloadUrl] = bytes;
                    }

                    string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                    if (ext is ".pllp" or ".pullpit")
                    {
                        var icon = ExtractIconInRam(bytes);
                        picRamIcon.Image?.Dispose();
                        picRamIcon.Image = icon;
                        sel.SubItems[2].Text = icon != null ? "✓ Ikona OK (RAM)" : "Brak app/icon/*.png";
                    }
                    else
                    {
                        sel.SubItems[2].Text = "Bez ikony ZIP";
                    }
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd RAM check: {ex.Message}");
                }
            };

            btnInstallToRepo.Click += async (_, _) =>
            {
                if (lv.SelectedItems.Count == 0) return;
                var entry = (GitHubRepoFileEntry)lv.SelectedItems[0].Tag!;
                string destDir = GetActiveRepoPath();
                Directory.CreateDirectory(destDir);
                string destFile = Path.Combine(destDir, entry.Name);

                try
                {
                    if (!ramCache.TryGetValue(entry.DownloadUrl, out byte[]? bytes))
                        bytes = await _http.GetByteArrayAsync(entry.DownloadUrl);

                    await File.WriteAllBytesAsync(destFile, bytes);
                    LogTop($"Pobrano i zapisano '{entry.Name}' -> {destDir}");
                    ScanRepoAndLayoutItems();
                    MessageBox.Show($"Zapisano '{entry.Name}' w:\n{destFile}", "SHARK OS X // Sklep");
                }
                catch (Exception ex)
                {
                    LogTop($"Błąd pobierania: {ex.Message}");
                }
            };

            dlg.Controls.AddRange(new Control[]
            {
                pnlHeader, lblApi, txtApiUrl, btnScanRepo, lblRawBase, txtRawBase,
                lv, picRamIcon, btnCheckIconRam, btnInstallToRepo
            });

            ApplyFontToAllControls(dlg);
            _ = FetchDirectoryAsync();
            dlg.ShowDialog(this);
        }

        // ================= APIs (TURSO & GITHUB CONTENTS) =================
        private async Task RefreshTrustedKeysFromTursoAsync(bool showErrors)
        {
            if (string.IsNullOrWhiteSpace(_cfg.TursoUrl) || string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
            {
                if (showErrors)
                    MessageBox.Show("Uzupełnij URL i Auth Token Turso w Ustawieniach.", "SHARK OS X");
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

                using var req = new HttpRequestMessage(HttpMethod.Post, endpoint);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.TursoAuthToken.Trim());
                req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                using var resp = await _http.SendAsync(req);
                string respText = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}");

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
                LogTop($"Zsynchronizowano {_trustedKeysCache.Count} kluczy Turso.");
            }
            catch (Exception ex)
            {
                LogTop($"Błąd Turso: {ex.Message}");
            }
        }

        private async Task<List<GitHubRepoFileEntry>> FetchGitHubContentsApiAsync(string apiUrl, string rawBaseUrl)
        {
            var entries = new List<GitHubRepoFileEntry>();
            string json = await _http.GetStringAsync(apiUrl);
            using var doc = JsonDocument.Parse(json);

            foreach (var el in doc.RootElement.EnumerateArray())
            {
                string type = el.TryGetProperty("type", out var tProp) ? tProp.GetString() ?? "" : "";
                string name = el.TryGetProperty("name", out var nProp) ? nProp.GetString() ?? "" : "";
                if (!type.Equals("file", StringComparison.OrdinalIgnoreCase)) continue;

                string path = el.TryGetProperty("path", out var pProp) ? pProp.GetString() ?? name : name;
                string dlUrl = el.TryGetProperty("download_url", out var dProp) ? dProp.GetString() ?? "" : "";
                long size = el.TryGetProperty("size", out var sProp) && sProp.TryGetInt64(out var sz) ? sz : 0;

                string cleanRawBase = rawBaseUrl.Trim().TrimEnd('/');
                string finalRawUrl = !string.IsNullOrWhiteSpace(cleanRawBase) ? $"{cleanRawBase}/{name}" : dlUrl;

                entries.Add(new GitHubRepoFileEntry
                {
                    Name = name,
                    Path = path,
                    Type = type,
                    DownloadUrl = finalRawUrl,
                    Size = size
                });
            }

            return entries;
        }

        // ================= SKANOWANIE PLIKÓW REPOZYTORIUM =================
        private void ScanRepoAndLayoutItems()
        {
            foreach (var it in _items)
                it.CustomIcon?.Dispose();
            _items.Clear();

            string activeRepo = GetActiveRepoPath();
            Directory.CreateDirectory(activeRepo);

            var files = Directory.GetFiles(activeRepo, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    string name = Path.GetFileName(f);
                    if (name.StartsWith(".", StringComparison.Ordinal)) return false;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    return ext is ".cs" or ".pllp" or ".pullpit" or ".txt" or ".json";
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
                    TryReadPackageMetadata(file, out authorKey, out icon);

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
            LogTop($"Wczytano {files.Count} plików z '{Path.GetFileName(activeRepo)}'.");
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
            int startX = 32;
            int startY = 74 - _scrollOffsetY;
            int cellW = 116;
            int cellH = 116;
            int usableW = Math.Max(320, ClientSize.Width - 64);
            int cols = Math.Max(1, usableW / cellW);

            for (int i = 0; i < _items.Count; i++)
            {
                string posKey = $"{_cfg.CurrentUser}:{Path.GetFileName(_items[i].SourcePath)}";
                if (_savedIconPositions.TryGetValue(posKey, out Point savedPt))
                {
                    _items[i].Bounds = new Rectangle(savedPt.X, savedPt.Y - _scrollOffsetY, 96, 100);
                }
                else
                {
                    int r = i / cols;
                    int c = i % cols;
                    _items[i].Bounds = new Rectangle(startX + c * cellW, startY + r * cellH, 96, 100);
                }
            }
        }

        // ================= KONCEPCYJNY WIN 12: PŁYWAJĄCA GÓRNA WYSPA + DOLNY DOCK =================
        private void BuildWin12TopIsland()
        {
            _topIsland.Height = 38;
            _topIsland.BackColor = _glassIsland;

            _topLogLabel.Location = new Point(14, 0);
            _topLogLabel.Height = 38;
            _topLogLabel.TextAlign = ContentAlignment.MiddleLeft;
            _topLogLabel.ForeColor = Color.FromArgb(125, 211, 252);
            _topLogLabel.Font = CreateActiveFont(8.5f, FontStyle.Bold);
            _topLogLabel.Text = "● Gotowy";
            _topLogLabel.Cursor = Cursors.Hand;
            _topLogLabel.Click += (_, _) => OpenFullLogsDialog();

            _userBadgeLabel.Height = 38;
            _userBadgeLabel.TextAlign = ContentAlignment.MiddleCenter;
            _userBadgeLabel.ForeColor = _textLight;
            _userBadgeLabel.Font = CreateActiveFont(8.8f, FontStyle.Bold);
            _userBadgeLabel.Cursor = Cursors.Hand;
            _userBadgeLabel.Click += (_, _) => OpenUsersAndPasswordsDialog();

            _btnMute.FlatStyle = FlatStyle.Flat;
            _btnMute.Size = new Size(76, 26);
            _btnMute.Cursor = Cursors.Hand;
            _btnMute.FlatAppearance.BorderSize = 0;
            _btnMute.Font = CreateActiveFont(8f, FontStyle.Bold);
            _btnMute.Click += (_, _) => ToggleSystemMute();

            _btnLockTop.Text = "🔒";
            _btnLockTop.FlatStyle = FlatStyle.Flat;
            _btnLockTop.BackColor = Color.FromArgb(38, 50, 74);
            _btnLockTop.ForeColor = _textLight;
            _btnLockTop.Size = new Size(34, 26);
            _btnLockTop.Cursor = Cursors.Hand;
            _btnLockTop.FlatAppearance.BorderSize = 0;
            _btnLockTop.Click += (_, _) => ShowLockScreen();

            _topClockLabel.Height = 38;
            _topClockLabel.TextAlign = ContentAlignment.MiddleRight;
            _topClockLabel.ForeColor = _textLight;
            _topClockLabel.Font = CreateActiveFont(8.8f, FontStyle.Bold);

            _topIsland.Controls.AddRange(new Control[] { _topLogLabel, _userBadgeLabel, _btnMute, _btnLockTop, _topClockLabel });
            Controls.Add(_topIsland);
        }

        private void BuildWin12BottomDock()
        {
            _bottomDock.Height = 56;
            _bottomDock.BackColor = _glassIsland;

            Button MakeDockBtn(string text, Color bg, int w, Action onClick)
            {
                var b = new Button
                {
                    Text = text,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = bg,
                    ForeColor = Color.White,
                    Font = CreateActiveFont(9f, FontStyle.Bold),
                    Size = new Size(w, 38),
                    Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderSize = 0;
                b.Resize += (_, _) => ApplyRoundedRegion(b, 10);
                ApplyRoundedRegion(b, 10);
                b.Click += (_, _) => onClick();
                return b;
            }

            var btnStart = MakeDockBtn("🦈 Start", _accentBlue, 90, ToggleStartMenu);
            btnStart.Location = new Point(12, 9);

            var btnPickDisk = MakeDockBtn("📂 Dodaj plik", Color.FromArgb(38, 50, 74), 112, PickFilesFromDiskAndSave);
            btnPickDisk.Location = new Point(108, 9);

            var btnStore = MakeDockBtn("🛒 Sklep", Color.FromArgb(38, 50, 74), 92, () => _ = OpenGitHubRepoStoreDialogAsync());
            btnStore.Location = new Point(226, 9);

            var btnSettings = MakeDockBtn("⚙️", Color.FromArgb(38, 50, 74), 40, OpenSettingsDialog);
            btnSettings.Location = new Point(324, 9);

            var btnRefresh = MakeDockBtn("↻", Color.FromArgb(38, 50, 74), 40, ScanRepoAndLayoutItems);
            btnRefresh.Location = new Point(370, 9);

            _runningAppsFlow.Location = new Point(420, 9);
            _runningAppsFlow.Size = new Size(340, 38);
            _runningAppsFlow.FlowDirection = FlowDirection.LeftToRight;
            _runningAppsFlow.WrapContents = false;

            _bottomDock.Controls.AddRange(new Control[] { btnStart, btnPickDisk, btnStore, btnSettings, btnRefresh, _runningAppsFlow });
            Controls.Add(_bottomDock);
        }

        private void LayoutWin12Chrome()
        {
            // Pływająca górna wyspa
            int topMarginX = 18;
            _topIsland.Location = new Point(topMarginX, 12);
            _topIsland.Size = new Size(Math.Max(520, ClientSize.Width - topMarginX * 2), 38);
            ApplyRoundedRegion(_topIsland, 14);

            _topClockLabel.Size = new Size(135, 38);
            _topClockLabel.Location = new Point(_topIsland.Width - 148, 0);

            _btnLockTop.Location = new Point(_topClockLabel.Left - 42, 6);
            _btnMute.Location = new Point(_btnLockTop.Left - 82, 6);

            _userBadgeLabel.Size = new Size(130, 38);
            _userBadgeLabel.Location = new Point(_btnMute.Left - 138, 0);

            _topLogLabel.Size = new Size(Math.Max(140, _userBadgeLabel.Left - 24), 38);

            // Pływający wyśrodkowany dock na dole
            int dockW = Math.Min(ClientSize.Width - 36, 780);
            _bottomDock.Size = new Size(dockW, 56);
            _bottomDock.Location = new Point((ClientSize.Width - dockW) / 2, ClientSize.Height - 68);
            _runningAppsFlow.Width = Math.Max(80, dockW - 432);
            ApplyRoundedRegion(_bottomDock, 18);

            if (_isAviPlaying)
            {
                _aviVideoHost.Bounds = ClientRectangle;
                mciSendString($"put shark_wp window at 0 0 {ClientSize.Width} {ClientSize.Height}", null, 0, IntPtr.Zero);
            }
        }

        private void BuildStartMenu()
        {
            _startMenu.Size = new Size(330, 415);
            _startMenu.BackColor = _glassIsland;
            _startMenu.Visible = false;

            int y = 14;
            void AddMenuBtn(string text, Action onClick)
            {
                var b = new Button
                {
                    Text = text,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(34, 45, 68),
                    ForeColor = _textLight,
                    Font = CreateActiveFont(9.2f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(12, 0, 0, 0),
                    Size = new Size(302, 38),
                    Location = new Point(14, y),
                    Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderSize = 0;
                ApplyRoundedRegion(b, 10);
                b.Click += (_, _) =>
                {
                    _startMenu.Visible = false;
                    onClick();
                };
                _startMenu.Controls.Add(b);
                y += 44;
            }

            AddMenuBtn("📂 Wybierz pliki z dysku i zapisz", PickFilesFromDiskAndSave);
            AddMenuBtn("🛒 Sklep z repozytorium GitHub", () => _ = OpenGitHubRepoStoreDialogAsync());
            AddMenuBtn("🖼️ Tapeta i Czcionka (RAW / Dysk)", OpenSettingsDialog);
            AddMenuBtn("👤 Użytkownicy i hasła (.txt)", OpenUsersAndPasswordsDialog);
            AddMenuBtn("🔒 Zablokuj ekran (Lock Screen)", ShowLockScreen);
            AddMenuBtn("📁 Otwórz folder src_repo", () =>
            {
                string p = GetActiveRepoPath();
                Directory.CreateDirectory(p);
                Process.Start("explorer.exe", p);
            });
            AddMenuBtn("📋 Wszystkie logi systemowe", OpenFullLogsDialog);
            AddMenuBtn("⏻ Wyjdź z SHARK OS X", Close);

            ApplyRoundedRegion(_startMenu, 16);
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
            _startMenu.Location = new Point(_bottomDock.Left, _bottomDock.Top - _startMenu.Height - 10);
            ApplyRoundedRegion(_startMenu, 16);
            _startMenu.Visible = true;
            _startMenu.BringToFront();
        }

        private void UpdateClock()
        {
            _topClockLabel.Text = DateTime.Now.ToString("HH:mm · d MMM");
        }

        // ================= EKRAN BLOKADY I UŻYTKOWNICY =================
        private void BuildLockScreen()
        {
            _lockScreen.Dock = DockStyle.Fill;
            _lockScreen.BackColor = _bgDeep;
            _lockScreen.Visible = false;

            var card = new Panel
            {
                Size = new Size(420, 280),
                BackColor = _glassIsland
            };

            void CenterCard()
            {
                card.Location = new Point(
                    Math.Max(0, (_lockScreen.Width - card.Width) / 2),
                    Math.Max(0, (_lockScreen.Height - card.Height) / 2)
                );
                ApplyRoundedRegion(card, 18);
            }
            _lockScreen.Resize += (_, _) => CenterCard();

            var lblLockTitle = new Label
            {
                Text = "🔒 SHARK OS X",
                Location = new Point(24, 22),
                Size = new Size(370, 28),
                ForeColor = _textLight,
                Font = CreateActiveFont(12f, FontStyle.Bold)
            };

            var lblUser = new Label
            {
                Text = "Użytkownik:",
                Location = new Point(24, 64),
                Size = new Size(120, 20),
                ForeColor = _textMuted
            };

            _lockUserCombo.Location = new Point(24, 86);
            _lockUserCombo.Size = new Size(370, 28);
            _lockUserCombo.DropDownStyle = ComboBoxStyle.DropDownList;

            var lblPass = new Label
            {
                Text = "Hasło (puste jeśli brak w password.txt):",
                Location = new Point(24, 124),
                Size = new Size(370, 20),
                ForeColor = _textMuted
            };

            _lockPassInput.Location = new Point(24, 146);
            _lockPassInput.Size = new Size(370, 28);
            _lockPassInput.UseSystemPasswordChar = true;

            _lockStatusLabel.Location = new Point(24, 182);
            _lockStatusLabel.Size = new Size(370, 22);
            _lockStatusLabel.ForeColor = _warnAmber;
            _lockStatusLabel.Font = CreateActiveFont(8.5f, FontStyle.Bold);

            var btnUnlock = new Button
            {
                Text = "🔓 Odblokuj",
                Location = new Point(24, 214),
                Size = new Size(370, 38),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = CreateActiveFont(9.5f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnUnlock.FlatAppearance.BorderSize = 0;
            ApplyRoundedRegion(btnUnlock, 10);

            void TryUnlock()
            {
                string selectedUser = _lockUserCombo.SelectedItem?.ToString() ?? "Admin";
                string? expectedPass = ReadUserPasswordTxt(selectedUser);

                if (expectedPass != null && _lockPassInput.Text != expectedPass)
                {
                    _lockStatusLabel.Text = "Nieprawidłowe hasło!";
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
        }

        private void OpenUsersAndPasswordsDialog()
        {
            EnsureUserDirectoriesExist();

            using var dlg = new Form
            {
                Text = "SHARK OS X // Użytkownicy i hasła (.txt)",
                Size = new Size(720, 450),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgMid,
                ForeColor = _textLight
            };

            var lstUsers = new ListBox
            {
                Location = new Point(16, 18),
                Size = new Size(200, 310),
                BackColor = _bgDeep,
                ForeColor = _textLight,
                Font = CreateActiveFont(10f, FontStyle.Bold)
            };

            var lblUserDetails = new Label
            {
                Location = new Point(232, 18),
                Size = new Size(455, 92),
                ForeColor = _textLight
            };

            var txtNewPass = new TextBox
            {
                PlaceholderText = "Hasło (opcjonalne)...",
                Location = new Point(232, 126),
                Size = new Size(300, 28),
                BackColor = _bgDeep,
                ForeColor = _textLight
            };

            var btnSavePassTxt = new Button
            {
                Text = "💾 Zapisz .txt",
                Location = new Point(540, 125),
                Size = new Size(145, 30),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var btnResetPassTxt = new Button
            {
                Text = "🗑️ Resetuj hasło (.txt)",
                Location = new Point(232, 166),
                Size = new Size(215, 34),
                BackColor = _warnAmber,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var btnOpenUserFolder = new Button
            {
                Text = "📂 Folder użytkownika",
                Location = new Point(455, 166),
                Size = new Size(230, 34),
                BackColor = Color.FromArgb(38, 50, 74),
                ForeColor = _textLight,
                FlatStyle = FlatStyle.Flat
            };

            var txtAddUser = new TextBox
            {
                PlaceholderText = "Nowy użytkownik...",
                Location = new Point(232, 226),
                Size = new Size(300, 28),
                BackColor = _bgDeep,
                ForeColor = _textLight
            };

            var btnAddUser = new Button
            {
                Text = "➕ Dodaj",
                Location = new Point(540, 225),
                Size = new Size(145, 30),
                BackColor = _trustGreen,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };

            var btnSwitchUser = new Button
            {
                Text = "✔ Przełącz na wybranego użytkownika",
                Location = new Point(232, 276),
                Size = new Size(453, 42),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = CreateActiveFont(9.5f, FontStyle.Bold),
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

            void RefreshDetails()
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u)) return;

                if (u.Equals("Admin", StringComparison.OrdinalIgnoreCase))
                {
                    lblUserDetails.Text = $"Konto: Admin (Współdzielone)\nFolder: {_sharedRepoPath}\nBrak password.txt.";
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
                    lblUserDetails.Text = $"Użytkownik: {u}\nFolder: {folder}\nPlik hasła: {passFile}\nStatus: {(currentPass == null ? "Bez hasła" : "Hasło ustawione")}";
                    txtNewPass.Enabled = true;
                    btnSavePassTxt.Enabled = true;
                    btnResetPassTxt.Enabled = true;
                    txtNewPass.Text = currentPass ?? string.Empty;
                }
            }

            lstUsers.SelectedIndexChanged += (_, _) => RefreshDetails();

            btnSavePassTxt.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u) || u.Equals("Admin", StringComparison.OrdinalIgnoreCase)) return;
                EnsureUserDirectoriesExist();
                File.WriteAllText(GetUserPasswordTxtPath(u), txtNewPass.Text, Encoding.UTF8);
                LogTop($"Zapisano password.txt dla '{u}'.");
                RefreshDetails();
            };

            btnResetPassTxt.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u) || u.Equals("Admin", StringComparison.OrdinalIgnoreCase)) return;
                string pf = GetUserPasswordTxtPath(u);
                if (File.Exists(pf)) File.Delete(pf);
                File.WriteAllText(pf, string.Empty, Encoding.UTF8);
                txtNewPass.Text = string.Empty;
                LogTop($"Zresetowano hasło dla '{u}'.");
                RefreshDetails();
            };

            btnOpenUserFolder.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u)) return;
                string target = u.Equals("Admin", StringComparison.OrdinalIgnoreCase) ? _sharedRepoPath : GetUserFolderPath(u);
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
                    LogTop($"Dodano użytkownika '{clean}'.");
                }
                txtAddUser.Clear();
            };

            btnSwitchUser.Click += (_, _) =>
            {
                string? u = lstUsers.SelectedItem?.ToString();
                if (string.IsNullOrWhiteSpace(u)) return;
                if (ReadUserPasswordTxt(u) != null)
                {
                    MessageBox.Show($"Użytkownik '{u}' wymaga hasła. Użyj ekranu blokady.", "SHARK OS X");
                    return;
                }
                _cfg.CurrentUser = u;
                SaveLocalConfig();
                UpdateUserBadge();
                ScanRepoAndLayoutItems();
                dlg.Close();
            };

            dlg.Controls.AddRange(new Control[]
            {
                lstUsers, lblUserDetails, txtNewPass, btnSavePassTxt,
                btnResetPassTxt, btnOpenUserFolder, txtAddUser, btnAddUser, btnSwitchUser
            });

            ApplyFontToAllControls(dlg);
            ReloadList();
            dlg.ShowDialog(this);
        }

        // ================= USTAWIENIA: TAPETA (AVI/OBRAZ Z DYSKU LUB RAW) + CZCIONKA =================
        private void OpenSettingsDialog()
        {
            using var dlg = new Form
            {
                Text = "SHARK OS X // Personalizacja (Tapeta AVI, Czcionka, RAW, API)",
                Size = new Size(700, 580),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = _bgMid,
                ForeColor = _textLight
            };

            int y = 16;
            TextBox AddField(string label, string val, int width = 390)
            {
                dlg.Controls.Add(new Label { Text = label, Location = new Point(16, y + 3), Size = new Size(165, 22), ForeColor = _textLight });
                var tb = new TextBox { Text = val, Location = new Point(185, y), Size = new Size(width, 26), BackColor = _bgDeep, ForeColor = _textLight };
                dlg.Controls.Add(tb);
                y += 34;
                return tb;
            }

            var txtOsLogo = AddField("Logo OS (RAW):", _cfg.OsLogoRawUrl, 485);
            var txtStoreLogo = AddField("Logo Sklepu (RAW):", _cfg.StoreLogoRawUrl, 485);
            var txtWpRaw = AddField("Tapeta AVI/IMG (RAW):", _cfg.WallpaperRawUrl, 485);

            // Lokalna tapeta z dysku (.avi, .png, .jpg, .gif)
            int wpRowY = y;
            var txtLocalWp = AddField("Tapeta lokalna (dysk):", _cfg.LocalWallpaperPath, 375);
            var btnBrowseWp = new Button
            {
                Text = "📂 Wybierz...",
                Location = new Point(568, wpRowY - 1),
                Size = new Size(102, 28),
                BackColor = Color.FromArgb(38, 50, 74),
                ForeColor = _textLight,
                FlatStyle = FlatStyle.Flat
            };
            btnBrowseWp.Click += (_, _) =>
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Wybierz tapetę (ruchome .avi lub obraz .png/.jpg/.gif)",
                    Filter = "Tapety (*.avi;*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.avi;*.png;*.jpg;*.jpeg;*.gif;*.bmp|Wszystkie pliki (*.*)|*.*"
                };
                if (ofd.ShowDialog(dlg) == DialogResult.OK)
                    txtLocalWp.Text = ofd.FileName;
            };
            dlg.Controls.Add(btnBrowseWp);

            var txtFontRaw = AddField("Czcionka TTF (RAW):", _cfg.FontRawUrl, 485);

            // Lokalny plik czcionki z dysku (.ttf, .otf)
            int fontFileRowY = y;
            var txtLocalFont = AddField("Plik czcionki (dysk):", _cfg.LocalFontFilePath, 375);
            var btnBrowseFontFile = new Button
            {
                Text = "📂 .TTF/.OTF",
                Location = new Point(568, fontFileRowY - 1),
                Size = new Size(102, 28),
                BackColor = Color.FromArgb(38, 50, 74),
                ForeColor = _textLight,
                FlatStyle = FlatStyle.Flat
            };
            btnBrowseFontFile.Click += (_, _) =>
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Wybierz plik czcionki (.ttf / .otf)",
                    Filter = "Czcionki (*.ttf;*.otf)|*.ttf;*.otf|Wszystkie pliki (*.*)|*.*"
                };
                if (ofd.ShowDialog(dlg) == DialogResult.OK)
                    txtLocalFont.Text = ofd.FileName;
            };
            dlg.Controls.Add(btnBrowseFontFile);

            var txtStoreApi = AddField("GitHub Contents API:", _cfg.StoreContentsApiUrl, 485);
            var txtStoreRawBase = AddField("GitHub RAW Base:", _cfg.StoreRawBaseUrl, 485);
            var txtTursoUrl = AddField("Turso URL:", _cfg.TursoUrl, 485);
            var txtTursoToken = AddField("Turso Auth Token:", _cfg.TursoAuthToken, 485);

            dlg.Controls.Add(new Label { Text = "Aktywna czcionka:", Location = new Point(16, y + 4), Size = new Size(165, 22), ForeColor = _textLight });
            var cmbFont = new ComboBox
            {
                Location = new Point(185, y),
                Size = new Size(295, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = _bgDeep,
                ForeColor = _textLight
            };
            cmbFont.Items.Add("GitHubDefault");
            cmbFont.Items.Add("CustomFileFont");
            foreach (var ff in FontFamily.Families.Take(80))
                cmbFont.Items.Add(ff.Name);
            if (!cmbFont.Items.Contains(_cfg.SelectedFontName))
                cmbFont.Items.Add(_cfg.SelectedFontName);
            cmbFont.SelectedItem = _cfg.SelectedFontName;

            var numSize = new NumericUpDown
            {
                Location = new Point(488, y),
                Size = new Size(74, 26),
                DecimalPlaces = 1,
                Increment = 0.5M,
                Minimum = 7M,
                Maximum = 24M,
                BackColor = _bgDeep,
                ForeColor = _textLight,
                Value = (decimal)Math.Clamp(_cfg.FontSize, 7f, 24f)
            };

            var btnPickSystemFont = new Button
            {
                Text = "System...",
                Location = new Point(568, y - 1),
                Size = new Size(102, 28),
                BackColor = Color.FromArgb(38, 50, 74),
                ForeColor = _textLight,
                FlatStyle = FlatStyle.Flat
            };
            btnPickSystemFont.Click += (_, _) =>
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
            dlg.Controls.AddRange(new Control[] { cmbFont, numSize, btnPickSystemFont });
            y += 46;

            var btnSaveAndApply = new Button
            {
                Text = "💾 Zapisz i zastosuj tapetę, czcionkę oraz zasoby",
                Location = new Point(185, y),
                Size = new Size(485, 40),
                BackColor = _accentBlue,
                ForeColor = Color.White,
                Font = CreateActiveFont(9.5f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat
            };
            btnSaveAndApply.Click += async (_, _) =>
            {
                _cfg.OsLogoRawUrl = txtOsLogo.Text.Trim();
                _cfg.StoreLogoRawUrl = txtStoreLogo.Text.Trim();
                _cfg.WallpaperRawUrl = txtWpRaw.Text.Trim();
                _cfg.LocalWallpaperPath = txtLocalWp.Text.Trim();
                _cfg.FontRawUrl = txtFontRaw.Text.Trim();
                _cfg.LocalFontFilePath = txtLocalFont.Text.Trim();
                _cfg.StoreContentsApiUrl = txtStoreApi.Text.Trim();
                _cfg.StoreRawBaseUrl = txtStoreRawBase.Text.Trim();
                _cfg.TursoUrl = txtTursoUrl.Text.Trim();
                _cfg.TursoAuthToken = txtTursoToken.Text.Trim();
                _cfg.SelectedFontName = cmbFont.SelectedItem?.ToString() ?? "GitHubDefault";
                _cfg.FontSize = (float)numSize.Value;

                if (!string.IsNullOrWhiteSpace(_cfg.LocalFontFilePath) && File.Exists(_cfg.LocalFontFilePath))
                    LoadFontFromFile(_cfg.LocalFontFilePath);
                else
                    ApplyFontToAllControls(this);

                if (!string.IsNullOrWhiteSpace(_cfg.LocalWallpaperPath) && File.Exists(_cfg.LocalWallpaperPath))
                    ApplyWallpaperFromFile(_cfg.LocalWallpaperPath);

                SaveLocalConfig();
                LogTop("Zapisano personalizację (tapeta i czcionka aktywne).");

                await LoadGitHubAssetsAsync();
                if (!string.IsNullOrWhiteSpace(_cfg.TursoUrl) && !string.IsNullOrWhiteSpace(_cfg.TursoAuthToken))
                {
                    await RefreshTrustedKeysFromTursoAsync(showErrors: false);
                    ScanRepoAndLayoutItems();
                }
                dlg.Close();
            };

            dlg.Controls.Add(btnSaveAndApply);
            ApplyFontToAllControls(dlg);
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
        }

        private void UpdateMuteButtonAppearance()
        {
            if (_cfg.IsMuted)
            {
                _btnMute.Text = "🔇 MUTE";
                _btnMute.BackColor = Color.FromArgb(153, 27, 27);
                _btnMute.ForeColor = Color.White;
            }
            else
            {
                _btnMute.Text = "🔊 AUDIO";
                _btnMute.BackColor = Color.FromArgb(38, 50, 74);
                _btnMute.ForeColor = _textLight;
            }
            ApplyRoundedRegion(_btnMute, 8);
        }

        // ================= RYSOWANIE MINIMALISTYCZNEGO PULPITU WIN 12 =================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            if (_staticOrGifWallpaperImage != null)
            {
                g.DrawImage(_staticOrGifWallpaperImage, ClientRectangle);
            }
            else if (!_isAviPlaying)
            {
                using var grad = new LinearGradientBrush(ClientRectangle, _bgDeep, _bgMid, 45f);
                g.FillRectangle(grad, ClientRectangle);

                // Subtelna poświata w stylu koncepcyjnego Windows 12 Bloom
                using var glowBrush = new SolidBrush(Color.FromArgb(24, 59, 130, 246));
                g.FillEllipse(glowBrush, ClientSize.Width / 2 - 360, ClientSize.Height / 2 - 260, 720, 520);
            }

            // Minimalistyczne logo SHARK OS X w prawym górnym rogu pod wyspą
            if (_githubOsLogoImage != null)
            {
                int logoSize = 76;
                g.DrawImage(_githubOsLogoImage, new Rectangle(ClientSize.Width - logoSize - 24, 64, logoSize, logoSize));
            }

            using var titleFont = CreateActiveFont(9.2f, FontStyle.Bold);
            using var badgeFont = CreateActiveFont(7.6f, FontStyle.Regular);

            foreach (var item in _items)
            {
                Rectangle r = item.Bounds;
                if (r.Bottom < 56 || r.Top > ClientSize.Height - 74) continue;

                bool isHovered = item == _hoveredItem;
                Color cardBg = isHovered ? Color.FromArgb(190, 38, 52, 80) : Color.FromArgb(145, 22, 30, 46);
                Color cardStroke = isHovered ? _accentBlue : Color.FromArgb(90, 148, 163, 184);

                using (var path = CreateRoundedPath(r, 14))
                using (var fillBrush = new SolidBrush(cardBg))
                using (var borderPen = new Pen(cardStroke, isHovered ? 1.5f : 1f))
                {
                    g.FillPath(fillBrush, path);
                    g.DrawPath(borderPen, path);
                }

                Rectangle iconBox = new Rectangle(r.X + (r.Width - 46) / 2, r.Y + 10, 46, 44);
                if (item.CustomIcon != null)
                {
                    g.DrawImage(item.CustomIcon, iconBox);
                }
                else
                {
                    string ext = Path.GetExtension(item.SourcePath).ToUpperInvariant().TrimStart('.');
                    if (string.IsNullOrWhiteSpace(ext)) ext = "FILE";
                    Color iconCol = item.IsPackage ? _accentBlue : Color.FromArgb(14, 165, 233);
                    using (var iconPath = CreateRoundedPath(iconBox, 10))
                    using (var ib = new SolidBrush(iconCol))
                    {
                        g.FillPath(ib, iconPath);
                    }
                    using var itxt = CreateActiveFont(8.2f, FontStyle.Bold);
                    var sfIcon = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(ext.Length > 5 ? ext[..5] : ext, itxt, Brushes.White, iconBox, sfIcon);
                }

                using var nameBrush = new SolidBrush(_textLight);
                var sf = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(item.Title, titleFont, nameBrush, new Rectangle(r.X + 4, r.Y + 58, r.Width - 8, 20), sf);

                string tagText = item.IsPackage
                    ? (item.IsTrusted ? $"✓ {item.TrustedAuthorName}" : "⚠ Nieznany")
                    : Path.GetExtension(item.SourcePath).ToLowerInvariant();
                Color tagCol = item.IsPackage ? (item.IsTrusted ? _trustGreen : _warnAmber) : _textMuted;
                using var tagBrush = new SolidBrush(tagCol);
                g.DrawString(tagText, badgeFont, tagBrush, new Rectangle(r.X + 4, r.Y + 78, r.Width - 8, 16), sf);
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
            else
            {
                var hover = _items.LastOrDefault(it => it.Bounds.Contains(e.Location));
                if (hover != _hoveredItem)
                {
                    _hoveredItem = hover;
                    Invalidate();
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingItem != null && _isDragging)
                SaveIconPositions();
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
                string ext = Path.GetExtension(hit.SourcePath).ToLowerInvariant();
                if (ext is ".cs" or ".pllp" or ".pullpit")
                {
                    _ = LaunchAppInsidePullPitAsync(hit);
                }
                else
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo { FileName = hit.SourcePath, UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        LogTop($"Błąd otwierania pliku: {ex.Message}");
                    }
                }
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
            LayoutWin12Chrome();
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
            int idx = _runningApps.Count % 6;

            var frame = new Panel
            {
                Size = new Size(840, 540),
                Location = new Point(44 + idx * 28, 66 + idx * 24),
                BackColor = _glassIsland
            };

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                BackColor = _bgDeep
            };

            var lblTitle = new Label
            {
                Text = title,
                ForeColor = _textLight,
                Font = CreateActiveFont(9f, FontStyle.Bold),
                Location = new Point(14, 8),
                AutoSize = true
            };

            var btnClose = new Button
            {
                Text = "✕",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(220, 38, 38),
                ForeColor = Color.White,
                Font = CreateActiveFont(8.5f, FontStyle.Bold),
                Size = new Size(28, 22),
                Location = new Point(frame.Width - 38, 6),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0;
            ApplyRoundedRegion(btnClose, 6);

            var host = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };

            titleBar.Controls.AddRange(new Control[] { lblTitle, btnClose });
            frame.Controls.Add(host);
            frame.Controls.Add(titleBar);
            ApplyRoundedRegion(frame, 14);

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
                BackColor = Color.FromArgb(38, 50, 74),
                ForeColor = _textLight,
                Font = CreateActiveFont(8.5f, FontStyle.Bold),
                Size = new Size(132, 38),
                Margin = new Padding(0, 0, 6, 0),
                Cursor = Cursors.Hand
            };
            taskBtn.FlatAppearance.BorderSize = 0;
            ApplyRoundedRegion(taskBtn, 10);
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
                    ForeColor = Color.FromArgb(71, 85, 105),
                    Font = CreateActiveFont(10f, FontStyle.Bold)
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
