using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.Services;

namespace VIRA.Mobile.Activities;

[Activity(
    Label = "Remote File Manager",
    Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize,
    Theme = "@style/AppTheme",
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class RemoteFileManagerActivity : Activity
{
    private string _deviceId = "";
    private string _deviceAlias = "";
    private string _deviceOS = "";
    private string _currentPath = "~";
    private string _parentPath = "";
    private string _separator = "/";

    private readonly RemoteDeviceManagerService _manager = new();

    private LinearLayout? _listContainer;
    private ScrollView? _scrollView;
    private EditText? _pathInput;
    private TextView? _statusText;
    private ProgressBar? _progressBar;
    private TextView? _statsText;
    private TextView? _subtitleText;
    private LinearLayout? _shortcutsLayout;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        _deviceId = Intent?.GetStringExtra("deviceId") ?? "";
        _deviceAlias = Intent?.GetStringExtra("deviceAlias") ?? "Unknown Node";
        _deviceOS = Intent?.GetStringExtra("deviceOS") ?? "Linux";
        _currentPath = Intent?.GetStringExtra("initialPath") ?? "~";

        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var serverUrl = prefs?.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
        var ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
        _manager.Configure(serverUrl, ownerToken);

        BuildUI();
        _ = LoadDirectoryAsync(_currentPath);
    }

    private void BuildUI()
    {
        var root = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        root.SetBackgroundColor(Color.ParseColor("#0B132B"));

        // 1. Header Bar
        var header = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        header.SetBackgroundColor(Color.ParseColor("#1C2541"));
        header.SetPadding(24, 28, 24, 28);
        header.SetGravity(GravityFlags.CenterVertical);

        var backBtn = new Button(this) { Text = "←", TextSize = 18 };
        backBtn.SetTextColor(Color.White);
        var bBg = new GradientDrawable();
        bBg.SetColor(Color.ParseColor("#3A506B"));
        bBg.SetCornerRadius(10);
        backBtn.Background = bBg;
        backBtn.Click += (s, e) => Finish();
        header.AddView(backBtn, new LinearLayout.LayoutParams(90, 85) { RightMargin = 16 });

        var titleLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical
        };
        var title = new TextView(this)
        {
            Text = $"📁 File Manager: {_deviceAlias}",
            TextSize = 16,
            Typeface = Typeface.DefaultBold
        };
        title.SetTextColor(Color.ParseColor("#38BDF8"));
        titleLayout.AddView(title);

        _subtitleText = new TextView(this)
        {
            Text = $"Headless Node ({_deviceOS}) • Silent Mode",
            TextSize = 11
        };
        _subtitleText.SetTextColor(Color.ParseColor("#94A3B8"));
        titleLayout.AddView(_subtitleText);
        header.AddView(titleLayout, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // Terminal Shortcut Button
        var termBtn = new Button(this) { Text = "💻 CLI", TextSize = 11 };
        termBtn.SetTextColor(Color.White);
        var tBg = new GradientDrawable();
        tBg.SetColor(Color.ParseColor("#0F172A"));
        tBg.SetStroke(2, Color.ParseColor("#38BDF8"));
        tBg.SetCornerRadius(10);
        termBtn.Background = tBg;
        termBtn.Click += (s, e) =>
        {
            var intent = new Intent(this, typeof(RemoteTerminalActivity));
            intent.PutExtra("deviceId", _deviceId);
            intent.PutExtra("deviceAlias", _deviceAlias);
            intent.PutExtra("deviceOS", _deviceOS);
            StartActivity(intent);
        };
        header.AddView(termBtn, new LinearLayout.LayoutParams(130, 85) { RightMargin = 12 });

        // Refresh Button
        var refreshBtn = new Button(this) { Text = "🔄", TextSize = 14 };
        refreshBtn.SetTextColor(Color.White);
        var rBg = new GradientDrawable();
        rBg.SetColor(Color.ParseColor("#3A506B"));
        rBg.SetCornerRadius(10);
        refreshBtn.Background = rBg;
        refreshBtn.Click += (s, e) => _ = LoadDirectoryAsync(_currentPath);
        header.AddView(refreshBtn, new LinearLayout.LayoutParams(90, 85));

        root.AddView(header);

        // 2. Path Navigation Bar
        var navBar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        navBar.SetBackgroundColor(Color.ParseColor("#1E293B"));
        navBar.SetPadding(20, 16, 20, 16);
        navBar.SetGravity(GravityFlags.CenterVertical);

        var upBtn = new Button(this) { Text = "⬆️", TextSize = 14 };
        upBtn.SetTextColor(Color.White);
        var uBg = new GradientDrawable();
        uBg.SetColor(Color.ParseColor("#334155"));
        uBg.SetCornerRadius(8);
        upBtn.Background = uBg;
        upBtn.Click += (s, e) =>
        {
            if (!string.IsNullOrEmpty(_parentPath) && _parentPath != _currentPath)
            {
                _ = LoadDirectoryAsync(_parentPath);
            }
            else if (_deviceOS.Contains("win", StringComparison.OrdinalIgnoreCase) && _currentPath != "drives")
            {
                _ = LoadDirectoryAsync("drives");
            }
            else
            {
                Toast.MakeText(this, "Sudah berada di direktori root/teratas.", ToastLength.Short)?.Show();
            }
        };
        navBar.AddView(upBtn, new LinearLayout.LayoutParams(90, 80) { RightMargin = 10 });

        var homeBtn = new Button(this) { Text = "🏠", TextSize = 14 };
        homeBtn.SetTextColor(Color.White);
        var hBg = new GradientDrawable();
        hBg.SetColor(Color.ParseColor("#334155"));
        hBg.SetCornerRadius(8);
        homeBtn.Background = hBg;
        homeBtn.Click += (s, e) => _ = LoadDirectoryAsync("~");
        navBar.AddView(homeBtn, new LinearLayout.LayoutParams(90, 80) { RightMargin = 10 });

        _pathInput = new EditText(this)
        {
            Text = _currentPath,
            TextSize = 13,
            Typeface = Typeface.Monospace
        };
        _pathInput.SetTextColor(Color.White);
        _pathInput.SetBackgroundColor(Color.ParseColor("#0F172A"));
        _pathInput.SetPadding(18, 12, 18, 12);
        var pBg = new GradientDrawable();
        pBg.SetColor(Color.ParseColor("#0F172A"));
        pBg.SetCornerRadius(8);
        _pathInput.Background = pBg;
        navBar.AddView(_pathInput, new LinearLayout.LayoutParams(0, 80) { Weight = 1, RightMargin = 10 });

        var goBtn = new Button(this) { Text = "➡️", TextSize = 14 };
        goBtn.SetTextColor(Color.White);
        var gBg = new GradientDrawable();
        gBg.SetColor(Color.ParseColor("#0284C7"));
        gBg.SetCornerRadius(8);
        goBtn.Background = gBg;
        goBtn.Click += (s, e) =>
        {
            var target = _pathInput.Text?.Trim();
            if (!string.IsNullOrEmpty(target))
                _ = LoadDirectoryAsync(target);
        };
        navBar.AddView(goBtn, new LinearLayout.LayoutParams(90, 80));

        root.AddView(navBar);

        // 3. Quick Shortcuts Row
        var shortcutsScroll = new HorizontalScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        shortcutsScroll.SetPadding(16, 12, 16, 12);
        shortcutsScroll.SetBackgroundColor(Color.ParseColor("#0F172A"));

        _shortcutsLayout = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal
        };
        shortcutsScroll.AddView(_shortcutsLayout);
        root.AddView(shortcutsScroll);

        PopulateShortcuts(_deviceOS);

        // 4. Progress & Status
        _progressBar = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal)
        {
            Indeterminate = true,
            Visibility = ViewStates.Gone
        };
        root.AddView(_progressBar);

        _statusText = new TextView(this)
        {
            Text = "Memuat berkas...",
            TextSize = 12,
            Visibility = ViewStates.Gone
        };
        _statusText.SetTextColor(Color.ParseColor("#94A3B8"));
        _statusText.SetPadding(24, 8, 24, 8);
        root.AddView(_statusText);

        // 5. File & Folder List Area
        _scrollView = new ScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 }
        };
        _listContainer = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        _listContainer.SetPadding(20, 16, 20, 16);
        _scrollView.AddView(_listContainer);
        root.AddView(_scrollView);

        // 6. Bottom Status & Actions Toolbar
        var bottomBar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        bottomBar.SetBackgroundColor(Color.ParseColor("#1E293B"));
        bottomBar.SetPadding(24, 18, 24, 18);
        bottomBar.SetGravity(GravityFlags.CenterVertical);

        _statsText = new TextView(this)
        {
            Text = "0 folder • 0 berkas",
            TextSize = 12
        };
        _statsText.SetTextColor(Color.ParseColor("#94A3B8"));
        bottomBar.AddView(_statsText, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var newFolderBtn = new Button(this) { Text = "➕ Folder Baru", TextSize = 11 };
        newFolderBtn.SetTextColor(Color.White);
        var nfBg = new GradientDrawable();
        nfBg.SetColor(Color.ParseColor("#0369A1"));
        nfBg.SetCornerRadius(8);
        newFolderBtn.Background = nfBg;
        newFolderBtn.Click += (s, e) => ShowCreateFolderDialog();
        bottomBar.AddView(newFolderBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, 75));

        root.AddView(bottomBar);

        SetContentView(root);
    }

    private void PopulateShortcuts(string os)
    {
        if (_shortcutsLayout == null) return;
        _shortcutsLayout.RemoveAllViews();

        bool isWin = os.Contains("win", StringComparison.OrdinalIgnoreCase);
        bool isAndroid = os.Contains("android", StringComparison.OrdinalIgnoreCase);

        if (isWin)
        {
            AddShortcut(_shortcutsLayout, "💻 Drives (C:, D:)", "drives");
            AddShortcut(_shortcutsLayout, "🏠 User Profile", "~");
            AddShortcut(_shortcutsLayout, "📥 Downloads", "downloads");
            AddShortcut(_shortcutsLayout, "📄 Documents", "documents");
            AddShortcut(_shortcutsLayout, "🖥️ Desktop", "desktop");
        }
        else if (isAndroid)
        {
            AddShortcut(_shortcutsLayout, "📱 Internal Storage", "/storage/emulated/0");
            AddShortcut(_shortcutsLayout, "📥 Downloads", "downloads");
            AddShortcut(_shortcutsLayout, "📷 DCIM", "dcim");
            AddShortcut(_shortcutsLayout, "📄 Documents", "documents");
            AddShortcut(_shortcutsLayout, "🎵 Music", "music");
            AddShortcut(_shortcutsLayout, "🎬 Movies", "movies");
        }
        else
        {
            AddShortcut(_shortcutsLayout, "🏠 Home (~)", "~");
            AddShortcut(_shortcutsLayout, "📥 Downloads", "downloads");
            AddShortcut(_shortcutsLayout, "📄 Documents", "documents");
            AddShortcut(_shortcutsLayout, "🖥️ Desktop", "desktop");
            AddShortcut(_shortcutsLayout, "🚀 Multi-code (Eagle)", "multi-code");
            AddShortcut(_shortcutsLayout, "🌾 Harvestmoon", "harvestmoon");
            AddShortcut(_shortcutsLayout, "📁 Root (/)", "/");
        }
    }

    private void AddShortcut(LinearLayout container, string label, string targetPath)
    {
        var btn = new Button(this)
        {
            Text = label,
            TextSize = 11
        };
        btn.SetTextColor(Color.White);
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor("#1E293B"));
        bg.SetStroke(1, Color.ParseColor("#475569"));
        bg.SetCornerRadius(14);
        btn.Background = bg;
        btn.SetPadding(20, 6, 20, 6);
        btn.Click += (s, e) => _ = LoadDirectoryAsync(targetPath);

        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, 70)
        {
            RightMargin = 12
        };
        container.AddView(btn, lp);
    }

    private async Task LoadDirectoryAsync(string path)
    {
        RunOnUiThread(() =>
        {
            _progressBar!.Visibility = ViewStates.Visible;
            _statusText!.Text = $"Memuat direktori: {path}...";
            _statusText!.Visibility = ViewStates.Visible;
            _listContainer?.RemoveAllViews();
        });

        var result = await _manager.GetRemoteDirectoryListingAsync(_deviceId, path);

        RunOnUiThread(() =>
        {
            _progressBar!.Visibility = ViewStates.Gone;
            _statusText!.Visibility = ViewStates.Gone;

            if (!result.Success)
            {
                var errView = new TextView(this)
                {
                    Text = $"❌ Gagal memuat direktori:\n{result.Error}",
                    TextSize = 14
                };
                errView.SetTextColor(Color.ParseColor("#EF4444"));
                errView.SetPadding(24, 24, 24, 24);
                _listContainer?.AddView(errView);
                return;
            }

            _currentPath = result.CurrentPath;
            _parentPath = result.ParentPath;
            _separator = string.IsNullOrEmpty(result.Separator) ? "/" : result.Separator;
            if (!string.IsNullOrEmpty(result.OS) && !string.Equals(result.OS, _deviceOS, StringComparison.OrdinalIgnoreCase))
            {
                _deviceOS = result.OS;
                if (_subtitleText != null)
                    _subtitleText.Text = $"Headless Node ({_deviceOS}) • Silent Mode";
                PopulateShortcuts(_deviceOS);
            }
            if (_pathInput != null) _pathInput.Text = _currentPath;

            var items = result.Items ?? new List<RemoteFileItem>();
            int dirCount = items.Count(i => i.IsDirectory);
            int fileCount = items.Count(i => !i.IsDirectory);
            if (_statsText != null)
                _statsText.Text = $"{dirCount} folder • {fileCount} berkas";

            if (items.Count == 0)
            {
                var emptyView = new TextView(this)
                {
                    Text = "📂 Folder ini kosong.",
                    TextSize = 14
                };
                emptyView.SetTextColor(Color.ParseColor("#64748B"));
                emptyView.SetPadding(24, 32, 24, 24);
                _listContainer?.AddView(emptyView);
                return;
            }

            // Render Directories first, then Files
            foreach (var item in items.Where(i => i.IsDirectory))
            {
                _listContainer?.AddView(CreateItemRow(item));
            }
            foreach (var item in items.Where(i => !i.IsDirectory))
            {
                _listContainer?.AddView(CreateItemRow(item));
            }
        });
    }

    private View CreateItemRow(RemoteFileItem item)
    {
        var row = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = 8
            }
        };
        row.SetPadding(20, 18, 20, 18);
        var bg = new GradientDrawable();
        bg.SetColor(Color.ParseColor(item.IsDirectory ? "#1E293B" : "#141E33"));
        bg.SetCornerRadius(10);
        row.Background = bg;
        row.SetGravity(GravityFlags.CenterVertical);

        // Icon
        string icon = GetIconForItem(item);
        var iconView = new TextView(this)
        {
            Text = icon,
            TextSize = 22
        };
        iconView.SetPadding(0, 0, 18, 0);
        row.AddView(iconView);

        // Info (Name & Subtitle)
        var infoLayout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var nameView = new TextView(this)
        {
            Text = item.Name,
            TextSize = 14,
            Typeface = item.IsDirectory ? Typeface.DefaultBold : Typeface.Default
        };
        nameView.SetTextColor(Color.ParseColor(item.IsDirectory ? "#38BDF8" : "#E2E8F0"));
        infoLayout.AddView(nameView);

        var details = item.IsDirectory
            ? "Folder"
            : $"{FormatFileSize(item.Size)} • {item.Modified:yyyy-MM-dd HH:mm}";
        var subView = new TextView(this)
        {
            Text = details,
            TextSize = 11
        };
        subView.SetTextColor(Color.ParseColor("#64748B"));
        infoLayout.AddView(subView);
        row.AddView(infoLayout, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // Action indicator or click
        if (item.IsDirectory)
        {
            var arrow = new TextView(this) { Text = "›", TextSize = 20 };
            arrow.SetTextColor(Color.ParseColor("#64748B"));
            row.AddView(arrow);
            row.Click += (s, e) => _ = LoadDirectoryAsync(item.Path);
        }
        else
        {
            row.Click += (s, e) => ShowFileActionDialog(item);
        }

        return row;
    }

    private void ShowFileActionDialog(RemoteFileItem file)
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle($"📄 {file.Name}");

        var options = new string[]
        {
            "📖 Lihat Isi File (Text Preview)",
            "💻 Buka Terminal di Folder Ini",
            "🗑️ Hapus File"
        };

        builder.SetItems(options, async (s, e) =>
        {
            if (e.Which == 0)
            {
                // Read File Preview
                Toast.MakeText(this, "Membaca berkas secara silent...", ToastLength.Short)?.Show();
                var readRes = await _manager.ReadRemoteFileAsync(_deviceId, file.Path);
                
                var viewBuilder = new AlertDialog.Builder(this);
                viewBuilder.SetTitle($"Pratinjau: {file.Name}");

                var scroll = new ScrollView(this);
                var text = new TextView(this)
                {
                    Text = readRes.Success ? readRes.Content : $"❌ {readRes.Error}",
                    TextSize = 12,
                    Typeface = Typeface.Monospace
                };
                text.SetTextColor(Color.ParseColor("#38BDF8"));
                text.SetBackgroundColor(Color.ParseColor("#0F172A"));
                text.SetPadding(24, 24, 24, 24);
                scroll.AddView(text);
                viewBuilder.SetView(scroll);
                viewBuilder.SetPositiveButton("Tutup", (ds, de) => { });
                viewBuilder.Show();
            }
            else if (e.Which == 1)
            {
                // Open CLI
                var intent = new Intent(this, typeof(RemoteTerminalActivity));
                intent.PutExtra("deviceId", _deviceId);
                intent.PutExtra("deviceAlias", _deviceAlias);
                intent.PutExtra("deviceOS", _deviceOS);
                StartActivity(intent);
            }
            else if (e.Which == 2)
            {
                // Delete File
                var confirm = new AlertDialog.Builder(this);
                confirm.SetTitle("Hapus Berkas");
                confirm.SetMessage($"Apakah Anda yakin ingin menghapus '{file.Name}' secara permanen?");
                confirm.SetPositiveButton("Hapus", async (cs, ce) =>
                {
                    var ok = await _manager.DeleteRemoteItemAsync(_deviceId, file.Path);
                    Toast.MakeText(this, ok ? "Berkas berhasil dihapus." : "Gagal menghapus berkas.", ToastLength.Short)?.Show();
                    _ = LoadDirectoryAsync(_currentPath);
                });
                confirm.SetNegativeButton("Batal", (cs, ce) => { });
                confirm.Show();
            }
        });

        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private void ShowCreateFolderDialog()
    {
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("Buat Folder Baru");

        var input = new EditText(this)
        {
            Hint = "Nama folder (e.g. Proyek_Baru)",
            TextSize = 14
        };
        builder.SetView(input);

        builder.SetPositiveButton("Buat", async (s, e) =>
        {
            var name = input.Text?.Trim();
            if (string.IsNullOrEmpty(name)) return;

            var sep = _separator;
            var newPath = _currentPath.EndsWith(sep) ? _currentPath + name : _currentPath + sep + name;
            var ok = await _manager.CreateRemoteDirectoryAsync(_deviceId, newPath);
            Toast.MakeText(this, ok ? $"Folder '{name}' dibuat." : "Gagal membuat folder.", ToastLength.Short)?.Show();
            _ = LoadDirectoryAsync(_currentPath);
        });

        builder.SetNegativeButton("Batal", (s, e) => { });
        builder.Show();
    }

    private static string GetIconForItem(RemoteFileItem item)
    {
        if (item.IsDirectory) return "📁";
        var ext = item.Extension.ToLowerInvariant();
        return ext switch
        {
            ".py" => "🐍",
            ".sh" or ".bat" or ".cmd" => "⚙️",
            ".txt" or ".md" or ".json" or ".log" or ".xml" or ".yml" or ".yaml" => "📄",
            ".zip" or ".tar" or ".gz" or ".7z" or ".rar" => "📦",
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" => "🖼️",
            ".mp3" or ".wav" or ".ogg" => "🎵",
            ".mp4" or ".mkv" or ".avi" => "🎬",
            ".pdf" => "📕",
            ".AppImage" or ".exe" => "🚀",
            _ => "📄"
        };
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int counter = 0;
        decimal number = bytes;
        while (Math.Round(number / 1024) >= 1)
        {
            number /= 1024;
            counter++;
        }
        return $"{number:n1} {suffixes[counter]}";
    }
}
