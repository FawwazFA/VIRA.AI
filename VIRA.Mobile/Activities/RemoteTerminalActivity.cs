using System;
using System.Collections.Generic;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using VIRA.Mobile.Services;

namespace VIRA.Mobile.Activities;

[Activity(
    Label = "Terminal",
    Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize,
    Theme = "@style/AppTheme",
    WindowSoftInputMode = SoftInput.AdjustResize)]
public class RemoteTerminalActivity : Activity
{
    private string _deviceId = "";
    private string _deviceAlias = "";
    private string _deviceOS = "";
    
    private RemoteDeviceManagerService _manager = new();
    
    private LinearLayout? _outputContainer;
    private ScrollView? _scrollView;
    private EditText? _inputField;
    private Button? _sendBtn;
    private TextView? _typingIndicator;
    
    private List<string> _history = new();
    private int _historyIndex = -1;
    
    private string _cwd = "~"; // Pseudo working directory tracker

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        
        _deviceId = Intent?.GetStringExtra("deviceId") ?? "";
        _deviceAlias = Intent?.GetStringExtra("deviceAlias") ?? "Unknown";
        _deviceOS = Intent?.GetStringExtra("deviceOS") ?? "Unknown";
        
        var prefs = GetSharedPreferences("vira_settings", FileCreationMode.Private);
        var serverUrl = prefs?.GetString("vira_server_url", "http://103.142.21.178:5153") ?? "http://103.142.21.178:5153";
        var ownerToken = prefs?.GetString("vira_owner_token", "VIRA-OWNER-CHANGE-ME") ?? "VIRA-OWNER-CHANGE-ME";
        _manager.Configure(serverUrl, ownerToken);

        BuildUI();
        
        // Initial welcome text
        AddOutputLine($"VIRA Remote Terminal", Color.ParseColor("#38BDF8"));
        AddOutputLine($"Connected to {_deviceAlias} ({_deviceOS})", Color.ParseColor("#22C55E"));
        AddOutputLine($"Session ID: {_deviceId}", Color.ParseColor("#94A3B8"));
        AddOutputLine("----------------------------------------", Color.ParseColor("#94A3B8"));
        AddOutputLine("");
    }

    private void BuildUI()
    {
        var root = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
        };
        root.SetBackgroundColor(Color.Black);

        // Header
        var header = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        header.SetBackgroundColor(Color.ParseColor("#1E293B"));
        header.SetPadding(20, 20, 20, 20);
        header.SetGravity(GravityFlags.CenterVertical);
        
        var title = new TextView(this)
        {
            Text = $"💻 Terminal: {_deviceAlias} [ONLINE]",
            TextSize = 16,
            Typeface = Typeface.Monospace
        };
        title.SetTextColor(Color.ParseColor("#38BDF8"));
        header.AddView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var cancelBtn = new Button(this)
        {
            Text = "× (Ctrl+C)",
            TextSize = 12
        };
        cancelBtn.SetBackgroundColor(Color.ParseColor("#EF4444"));
        cancelBtn.SetTextColor(Color.White);
        cancelBtn.Click += async (s, e) => 
        {
            Toast.MakeText(this, "Sending Ctrl+C...", ToastLength.Short)?.Show();
            await _manager.SendCommandAsync(_deviceId, "shell", "kill -INT -1"); // Basic cancel approach
            AddOutputLine("^C", Color.White);
        };
        header.AddView(cancelBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, 80));

        var closeBtn = new Button(this)
        {
            Text = "Close",
            TextSize = 12
        };
        closeBtn.SetBackgroundColor(Color.Transparent);
        closeBtn.SetTextColor(Color.ParseColor("#94A3B8"));
        closeBtn.Click += (s, e) => Finish();
        header.AddView(closeBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, 80));
        
        root.AddView(header);

        // Terminal Output Area
        _scrollView = new ScrollView(this)
        {
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 }
        };
        _outputContainer = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        _outputContainer.SetPadding(16, 16, 16, 16);
        _scrollView.AddView(_outputContainer);
        root.AddView(_scrollView);

        // Typing indicator
        _typingIndicator = new TextView(this)
        {
            Text = "Executing...",
            TextSize = 12,
            Typeface = Typeface.Monospace,
            Visibility = ViewStates.Gone
        };
        _typingIndicator.SetTextColor(Color.ParseColor("#F59E0B"));
        _typingIndicator.SetPadding(20, 10, 20, 10);
        root.AddView(_typingIndicator);

        // Bottom Input Bar
        var inputBar = new LinearLayout(this)
        {
            Orientation = Orientation.Horizontal,
            LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        };
        inputBar.SetBackgroundColor(Color.ParseColor("#0F172A"));
        inputBar.SetPadding(10, 10, 10, 10);
        inputBar.SetGravity(GravityFlags.CenterVertical);
        
        var promptText = new TextView(this)
        {
            Text = "$",
            TextSize = 16,
            Typeface = Typeface.Monospace
        };
        promptText.SetTextColor(Color.ParseColor("#22C55E"));
        promptText.SetPadding(10, 0, 10, 0);
        inputBar.AddView(promptText);

        _inputField = new EditText(this)
        {
            Hint = "Type command...",
            TextSize = 14,
            Typeface = Typeface.Monospace,
            InputType = Android.Text.InputTypes.TextFlagNoSuggestions | Android.Text.InputTypes.TextVariationVisiblePassword,
            ImeOptions = Android.Views.InputMethods.ImeAction.Send
        };
        _inputField.SetTextColor(Color.White);
        _inputField.SetHintTextColor(Color.ParseColor("#475569"));
        _inputField.Background = null;
        var inputParams = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 };
        inputBar.AddView(_inputField, inputParams);
        
        _inputField.EditorAction += (s, e) =>
        {
            if (e.ActionId == Android.Views.InputMethods.ImeAction.Send)
            {
                ExecuteCommand();
                e.Handled = true;
            }
        };

        var historyBar = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            LayoutParameters = new LinearLayout.LayoutParams(80, ViewGroup.LayoutParams.WrapContent)
        };
        
        var upBtn = new Button(this) { Text = "↑", TextSize = 12 };
        upBtn.SetPadding(0,0,0,0);
        upBtn.SetBackgroundColor(Color.Transparent);
        upBtn.SetTextColor(Color.ParseColor("#94A3B8"));
        upBtn.Click += (s, e) => NavigateHistory(-1);
        historyBar.AddView(upBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 60));

        var downBtn = new Button(this) { Text = "↓", TextSize = 12 };
        downBtn.SetPadding(0,0,0,0);
        downBtn.SetBackgroundColor(Color.Transparent);
        downBtn.SetTextColor(Color.ParseColor("#94A3B8"));
        downBtn.Click += (s, e) => NavigateHistory(1);
        historyBar.AddView(downBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 60));
        
        inputBar.AddView(historyBar);

        _sendBtn = new Button(this)
        {
            Text = "Send",
            TextSize = 12
        };
        _sendBtn.SetBackgroundColor(Color.ParseColor("#0284C7"));
        _sendBtn.SetTextColor(Color.White);
        _sendBtn.Click += (s, e) => ExecuteCommand();
        inputBar.AddView(_sendBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent));

        root.AddView(inputBar);
        SetContentView(root);
    }

    private void NavigateHistory(int dir)
    {
        if (_history.Count == 0) return;
        
        _historyIndex += dir;
        if (_historyIndex < 0) _historyIndex = -1;
        if (_historyIndex >= _history.Count) _historyIndex = _history.Count - 1;
        
        if (_historyIndex == -1)
        {
            if (_inputField != null) _inputField.Text = "";
        }
        else
        {
            if (_inputField != null)
            {
                _inputField.Text = _history[_history.Count - 1 - _historyIndex];
                _inputField.SetSelection(_inputField.Text?.Length ?? 0);
            }
        }
    }

    private void AddOutputLine(string text, Color? color = null)
    {
        RunOnUiThread(() =>
        {
            var tv = new TextView(this)
            {
                Text = text,
                TextSize = 13,
                Typeface = Typeface.Monospace
            };
            tv.SetTextColor(color ?? Color.White);
            tv.SetPadding(0, 2, 0, 2);
            // allow text selection
            tv.SetTextIsSelectable(true);
            
            _outputContainer?.AddView(tv);
            
            _scrollView?.Post(() =>
            {
                _scrollView.FullScroll(FocusSearchDirection.Down);
            });
        });
    }

    private async void ExecuteCommand()
    {
        var cmd = _inputField?.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(cmd)) return;

        // Reset history pointer
        _historyIndex = -1;
        
        // Add to history if it's different from last
        if (_history.Count == 0 || _history[_history.Count - 1] != cmd)
            _history.Add(cmd);

        if (_inputField != null) _inputField.Text = "";
        
        // Print the prompt and command
        AddOutputLine($"[{_deviceAlias} {_cwd}]$ {cmd}", Color.ParseColor("#FCD34D"));
        
        if (_typingIndicator != null) _typingIndicator.Visibility = ViewStates.Visible;
        if (_sendBtn != null) _sendBtn.Enabled = false;

        // Persistent cd workaround
        string actualCommand = cmd;
        if (cmd.StartsWith("cd "))
        {
            // if it's cd, we run cd && pwd to get new directory
            actualCommand = $"cd {_cwd} && {cmd} && pwd";
        }
        else if (_cwd != "~" && _cwd != "")
        {
            actualCommand = $"cd {_cwd} && {cmd}";
        }
        
        try
        {
            var result = await _manager.ExecuteShellAsync(_deviceId, actualCommand);
            
            if (cmd.StartsWith("cd ") && result.Success && !result.Output.Contains("[ERROR") && !result.Output.Contains("No such file"))
            {
                // the last line should be the new path
                var lines = result.Output.Trim().Split('\n');
                if (lines.Length > 0)
                {
                    _cwd = lines[lines.Length - 1].Trim();
                    // don't show the pwd output if we just did cd
                    result.Output = ""; 
                }
            }

            if (!string.IsNullOrEmpty(result.Output))
            {
                // Print standard output
                AddOutputLine(result.Output, result.Success ? Color.ParseColor("#E2E8F0") : Color.ParseColor("#EF4444"));
            }
        }
        catch (Exception ex)
        {
            AddOutputLine($"[LOCAL ERROR: {ex.Message}]", Color.ParseColor("#EF4444"));
        }
        finally
        {
            AddOutputLine("", Color.White); // empty line for spacing
            if (_typingIndicator != null) _typingIndicator.Visibility = ViewStates.Gone;
            if (_sendBtn != null) _sendBtn.Enabled = true;
            
            // Re-focus input
            _inputField?.RequestFocus();
        }
    }
}
