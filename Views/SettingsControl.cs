using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Helpers;
using GameIsland.Models;
using GameIsland.Views;
using System.Collections.Generic;

namespace GameIsland.Views;

[SettingsPageInfo("A1B2C3D4-0004-4AAA-8AAA-000000000004", "GameIsland 设置", "\uf4c9", "\uf4c8")]
public partial class SettingsControl : SettingsPageBase
{
    private readonly GameSettings _settings = GameSettings.Load();
    private ComboBox? _langBox;
    private bool _applyingLang;
    private CheckBox? _soundBox;
    private Slider? _volumeSlider;
    private TextBlock? _volumeLabel;

    private readonly List<System.Action> _localizers = new();

    public SettingsControl()
    {
        this.Unloaded += OnPageUnloaded;
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        Localization.Changed += OnLangChanged;
        ApplyLang();
    }

    private void OnLangChanged()
    {
        ApplyLang();
    }

    private void Localize(TextBlock tb, System.Func<string> getText)
    {
        void Apply() => tb.Text = getText();
        _localizers.Add(Apply);
        Apply();
    }

    private void BuildUI()
    {
        var scroll = new ScrollViewer();
        var root = new StackPanel
        {
            Spacing = 16,
            Margin = new Thickness(16)
        };

        var title = new TextBlock { FontSize = 18, FontWeight = FontWeight.SemiBold };
        Localize(title, () => Localization.Pick("GameIsland 小游戏合集", "GameIsland Mini-Games"));
        root.Children.Add(title);

        // 悬浮窗
        root.Children.Add(MakeHeader("悬浮窗", "Floating Window"));
        var openLauncher = new Button
        {
            Content = Localization.Pick("打开悬浮窗", "Open Launcher"),
            Padding = new Thickness(12, 6),
            Background = UiTheme.AccentBackgroundBrush,
            Foreground = UiTheme.AccentForegroundBrush,
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        openLauncher.Click += (_, _) => LauncherManager.Show();
        root.Children.Add(openLauncher);

        // 声音（背景音乐 + 游戏音效，统一总开关）
        root.Children.Add(MakeHeader("声音", "Sound"));
        _soundBox = new CheckBox
        {
            Content = Localization.Pick("启用声音（背景音乐 + 游戏音效）", "Enable sound (music + effects)"),
            IsChecked = _settings.MusicEnabled
        };
        _soundBox.IsCheckedChanged += (_, _) =>
        {
            var on = _soundBox.IsChecked == true;
            AudioManager.SetSound(on);
            _settings.MusicEnabled = on;
            _settings.SfxEnabled = on;
        };
        root.Children.Add(_soundBox);

        var volRow = new StackPanel { Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        _volumeLabel = new TextBlock
        {
            FontSize = 12,
            Foreground = UiTheme.SecondaryTextBrush
        };
        _volumeSlider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Value = _settings.MusicVolume,
            Width = 320,
            IsSnapToTickEnabled = true,
            TickFrequency = 5
        };
        _volumeSlider.ValueChanged += (_, _) =>
        {
            _settings.MusicVolume = (int)(_volumeSlider?.Value ?? _settings.MusicVolume);
            AudioManager.SetVolume(_settings.MusicVolume);
            UpdateVolumeLabel();
        };
        volRow.Children.Add(_volumeLabel);
        volRow.Children.Add(_volumeSlider);
        root.Children.Add(volRow);

        // 语言
        root.Children.Add(MakeHeader("语言", "Language"));
        _langBox = new ComboBox
        {
            Width = 180,
            ItemsSource = new List<ComboBoxItem>
            {
                new ComboBoxItem { Content = "中文", Tag = "zh" },
                new ComboBoxItem { Content = "English", Tag = "en" }
            }
        };
        _langBox.SelectionChanged += (_, _) =>
        {
            if (_applyingLang) return;
            if (_langBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                var lang = tag == "en" ? Lang.En : Lang.Zh;
                _settings.Language = lang;
                Localization.Current = lang;
                _settings.Save();
                ApplyLang();
            }
        };
        root.Children.Add(_langBox);

        // 上课与课间
        root.Children.Add(MakeHeader("上课与课间", "Class & Break"));
        var disableInClassBox = new CheckBox
        {
            Content = Localization.Pick("上课时禁用游戏", "Disable games during class"),
            IsChecked = _settings.DisableInClass
        };
        disableInClassBox.IsCheckedChanged += (_, _) =>
        {
            _settings.DisableInClass = disableInClassBox.IsChecked == true;
            _settings.Save();
            LauncherManager.OnClassStateChanged(LauncherManager.IsInClass, LauncherManager.IsInBreak);
        };
        root.Children.Add(disableInClassBox);

        var disableOnBreakBox = new CheckBox
        {
            Content = Localization.Pick("课间禁用游戏", "Disable games during break"),
            IsChecked = _settings.DisableOnBreak
        };
        disableOnBreakBox.IsCheckedChanged += (_, _) =>
        {
            _settings.DisableOnBreak = disableOnBreakBox.IsChecked == true;
            _settings.Save();
            LauncherManager.OnClassStateChanged(LauncherManager.IsInClass, LauncherManager.IsInBreak);
        };
        root.Children.Add(disableOnBreakBox);

        // 桌面快捷方式
        root.Children.Add(MakeHeader("桌面快捷方式", "Desktop Shortcuts"));

        var trayBox = new CheckBox
        {
            Content = Localization.Pick("显示系统托盘图标", "Show system tray icon"),
            IsChecked = _settings.TrayIconEnabled
        };
        trayBox.IsCheckedChanged += (_, _) =>
        {
            _settings.TrayIconEnabled = trayBox.IsChecked == true;
            _settings.Save();
            LauncherManager.SetTrayIconVisible(_settings.TrayIconEnabled);
        };
        root.Children.Add(trayBox);

        var launcherShortcutBtn = new Button
        {
            Content = Localization.Pick("创建游戏合集快捷方式", "Create GameIsland launcher shortcut"),
            Padding = new Thickness(12, 6),
            Background = UiTheme.AccentBackgroundBrush,
            Foreground = UiTheme.AccentForegroundBrush,
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        launcherShortcutBtn.Click += (_, _) => ShortcutHelper.CreateLauncherShortcut();
        root.Children.Add(launcherShortcutBtn);

        var gameShortcutRow = new StackPanel
        {
            Spacing = 8,
            Orientation = Orientation.Horizontal
        };
        var gameShortcutBox = new ComboBox { Width = 220 };
        foreach (var name in GameLauncherWindow.GetGameNames().OrderBy(x => x))
            gameShortcutBox.Items.Add(new ComboBoxItem { Content = name, Tag = name });
        if (gameShortcutBox.Items.Count > 0)
            gameShortcutBox.SelectedIndex = 0;
        var gameShortcutBtn = new Button
        {
            Content = Localization.Pick("创建该游戏快捷方式", "Create shortcut for selected game"),
            Padding = new Thickness(12, 6),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        gameShortcutBtn.Click += (_, _) =>
        {
            if (gameShortcutBox.SelectedItem is ComboBoxItem item && item.Tag is string name)
                ShortcutHelper.CreateGameShortcut(name);
        };
        gameShortcutRow.Children.Add(gameShortcutBox);
        gameShortcutRow.Children.Add(gameShortcutBtn);
        root.Children.Add(gameShortcutRow);


        root.Children.Add(new TextBlock
        {
            FontSize = 11,
            Foreground = UiTheme.MutedTextBrush,
            Margin = new Thickness(0, 14, 0, 0),
            Text = "© " + GameIsland.Plugin.AuthorSignature + " · Made with ClassIsland"
        });

        scroll.Content = root;
        Content = scroll;
    }

    private Border MakeHeader(string zh, string en)
    {
        var tb = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = UiTheme.HeaderTextBrush
        };
        Localize(tb, () => Localization.Pick(zh, en));
        return new Border
        {
            BorderBrush = UiTheme.SeparatorBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 6),
            Margin = new Thickness(0, 8, 0, 4),
            Child = tb
        };
    }

    private void UpdateVolumeLabel()
    {
        if (_volumeLabel != null)
            _volumeLabel.Text = Localization.Pick(
                $"音量: {_settings.MusicVolume}%",
                $"Volume: {_settings.MusicVolume}%");
    }

    private void ApplyLang()
    {
        _applyingLang = true;
        if (_langBox != null)
            _langBox.SelectedIndex = _settings.Language == Lang.En ? 1 : 0;
        _applyingLang = false;

        foreach (var apply in _localizers)
            apply();

        UpdateVolumeLabel();
    }

    private void OnPageUnloaded(object? sender, System.EventArgs e)
    {
        _settings.Save();
        Localization.Changed -= OnLangChanged;
        this.Unloaded -= OnPageUnloaded;
    }
}
