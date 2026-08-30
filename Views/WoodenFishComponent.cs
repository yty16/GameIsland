using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;
using System.Collections.Generic;
using System.IO;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-000A-4AAA-8AAA-00000000000A",
    "Wooden Fish 敲木鱼",
    description: "摸鱼解压，点击木鱼积攒功德 / Tap the wooden fish to relax and accumulate merit")]
public class WoodenFishComponent : ComponentBase, IGamePanel
{
    private const int DailyGoal = 108;
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly DispatcherTimer _resetTimer = new();
    private readonly DispatcherTimer _tipTimer = new();
    private readonly DispatcherTimer _autoTimer = new();
    private readonly DispatcherTimer _comboTimer = new();
    private readonly DispatcherTimer _saveTimer = new();
    private readonly Random _rng = new();
    private bool _autoTapping;
    private bool _dirty;
    private int _combo;
    private string _celebratedDate = "";

    private readonly List<string> _mantras = new()
    {
        Localization.Pick("善哉", "Well said"),
        Localization.Pick("功德无量", "Boundless merit"),
        Localization.Pick("心静自然凉", "A calm mind brings coolness"),
        Localization.Pick("南无阿弥陀佛", "Namo Amitabha"),
        Localization.Pick("随缘", "Go with the flow"),
        Localization.Pick("放下执念", "Let go of attachments"),
        Localization.Pick("诸事顺遂", "May all go well")
    };

    private Image? _fishImage;
    private ScaleTransform? _fishScale;
    private TextBlock? _meritText;
    private TextBlock? _tipText;
    private TextBlock? _mantraText;
    private TextBlock? _hintText;
    private TextBlock? _comboText;
    private Button? _autoButton;
    private Canvas? _floatCanvas;
    private readonly List<DispatcherTimer> _floatTimers = new();

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        this.Unloaded += OnUnloaded;
    }

    private void OnUnloaded(object? sender, EventArgs e)
    {
        _resetTimer.Stop();
        _tipTimer.Stop();
        _autoTimer.Stop();
        _comboTimer.Stop();
        _saveTimer.Stop();
        foreach (var t in _floatTimers) t.Stop();
        _floatTimers.Clear();
        _autoTapping = false;
        if (_dirty)
        {
            _settings.Save();
            _dirty = false;
        }
        this.Unloaded -= OnUnloaded;
    }

    private void BuildUI()
    {
        var root = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brush.Parse("#101010")
        };

        _meritText = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            Text = StatText()
        };
        root.Children.Add(_meritText);

        // 木鱼图片 + 功德飘字叠加层
        _fishScale = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
        _fishImage = LoadFishImage();

        var fishButton = new Button
        {
            Content = _fishImage,
            Width = 220,
            Height = 220,
            Padding = new Thickness(6),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            CornerRadius = new CornerRadius(16),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = true
        };
        // 用 Tapped 事件（鼠标/触摸点击都稳定触发，且每次只触发一次）
        // 不再检查 IsLeftButtonPressed / 调用 Pointer.Capture，避免 ClassIsland 宿主下鼠标左键检测失效导致敲不动
        fishButton.Tapped += (_, _) => TapFish(true);
        // 键盘：空格/回车敲木鱼，并阻止按钮默认再触发 Click（避免双击 +2）
        fishButton.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Space || e.Key == Key.Enter) e.Handled = true;
        };
        fishButton.KeyUp += (_, e) =>
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                TapFish(true);
                e.Handled = true;
            }
        };

        // 木鱼区域：按钮 + 飘字画布叠加
        var fishGrid = new Grid
        {
            Width = 220,
            Height = 220,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        fishGrid.Children.Add(fishButton);
        _floatCanvas = new Canvas
        {
            Width = 220,
            Height = 220,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        fishGrid.Children.Add(_floatCanvas);
        root.Children.Add(fishGrid);

        // 连击提示
        _comboText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#E65100"),
            TextAlignment = TextAlignment.Center,
            Opacity = 0
        };
        root.Children.Add(_comboText);

        // 触摸提示
        _hintText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#B0B0B0"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Text = Localization.Pick("点击/触摸木鱼，或按空格、回车积攒功德；按 A 自动敲击", "Tap the fish, or press Space / Enter to gain merit; press A for auto tap")
        };
        root.Children.Add(_hintText);

        // 自动敲击开关：触摸 / 键盘均可操作
        _autoButton = new Button
        {
            MinHeight = 48,
            MinWidth = 160,
            Padding = new Thickness(18, 10),
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            CornerRadius = new CornerRadius(10),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Focusable = true
        };
        _autoButton.Click += (_, _) => ToggleAuto();
        root.Children.Add(_autoButton);
        UpdateAutoButton();

        // 短暂提示（庆祝 / 特殊文字）
        _tipText = new TextBlock
        {
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#4CAF50"),
            TextAlignment = TextAlignment.Center,
            Opacity = 0
        };
        root.Children.Add(_tipText);

        // 随机偈语
        _mantraText = new TextBlock
        {
            FontSize = 13,
            Foreground = Brush.Parse("#B0B0B0"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_mantraText);

        // 缩放回弹
        _resetTimer.Interval = TimeSpan.FromMilliseconds(90);
        _resetTimer.Tick += (_, _) =>
        {
            _resetTimer.Stop();
            if (_fishScale != null)
            {
                _fishScale.ScaleX = 1.0;
                _fishScale.ScaleY = 1.0;
            }
        };

        // 提示淡出
        _tipTimer.Interval = TimeSpan.FromMilliseconds(900);
        _tipTimer.Tick += (_, _) =>
        {
            _tipTimer.Stop();
            if (_tipText != null) _tipText.Opacity = 0;
        };

        // 连击超时清空
        _comboTimer.Interval = TimeSpan.FromMilliseconds(1300);
        _comboTimer.Tick += (_, _) =>
        {
            _comboTimer.Stop();
            _combo = 0;
            UpdateCombo();
        };

        // 节流保存：避免自动敲击高频写盘
        _saveTimer.Interval = TimeSpan.FromMilliseconds(600);
        _saveTimer.Tick += (_, _) =>
        {
            if (_dirty)
            {
                _settings.Save();
                _dirty = false;
            }
        };

        // 自动敲击定时器
        _autoTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(120, _settings.AutoTapMs));
        _autoTimer.Tick += (_, _) => TapFish(false);

        _saveTimer.Start();

        Content = root;
        this.Background = Brush.Parse("#101010");

        // 键盘：空格/回车敲木鱼，A 切换自动；焦点在自动按钮上时空格交由其自身处理
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
    }

    private Image LoadFishImage()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://GameIsland/Assets/woodenfish.png"));
            var bitmap = new Avalonia.Media.Imaging.Bitmap(stream);
            return new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                Width = 200,
                Height = 200,
                RenderTransformOrigin = RelativePoint.Center,
                RenderTransform = _fishScale
            };
        }
        catch
        {
            return new Image
            {
                Width = 200,
                Height = 200,
                Source = null,
                Opacity = 0.3,
                RenderTransformOrigin = RelativePoint.Center,
                RenderTransform = _fishScale
            };
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space || e.Key == Key.Enter)
        {
            // 焦点在自动按钮时，空格应触发该按钮的切换，而非敲木鱼
            if (e.Source is Button { } b && b == _autoButton) return;
            TapFish(true);
            e.Handled = true;
        }
        else if (e.Key == Key.A)
        {
            ToggleAuto();
            e.Handled = true;
        }
    }

    private void ToggleAuto()
    {
        _autoTapping = !_autoTapping;
        if (_autoTapping)
        {
            _autoTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(120, _settings.AutoTapMs));
            _autoTimer.Start();
        }
        else
        {
            _autoTimer.Stop();
        }
        UpdateAutoButton();
    }

    private void UpdateAutoButton()
    {
        if (_autoButton == null) return;
        if (_autoTapping)
        {
            _autoButton.Content = Localization.Pick("⏸ 停止自动敲击", "⏸ Stop Auto Tap");
            _autoButton.Background = Brush.Parse("#C62828");
            _autoButton.Foreground = Brushes.White;
        }
        else
        {
            _autoButton.Content = Localization.Pick("▶ 自动敲击 (A)", "▶ Auto Tap (A)");
            _autoButton.Background = Brush.Parse("#4CAF50");
            _autoButton.Foreground = Brushes.White;
        }
    }

    private string StatText()
    {
        return Localization.Pick(
            $"已积功德 {_settings.Merit} · 今日 {_settings.TodayMerit}/{DailyGoal}",
            $"Merit {_settings.Merit} · Today {_settings.TodayMerit}/{DailyGoal}");
    }

    private void UpdateCombo()
    {
        if (_comboText == null) return;
        if (_combo >= 2)
        {
            _comboText.Text = Localization.Pick($"🔥 连击 x{_combo}", $"🔥 Combo x{_combo}");
            _comboText.Opacity = 1;
        }
        else
        {
            _comboText.Opacity = 0;
        }
    }

    private void TapFish(bool manual)
    {
        // 缩放反馈
        if (_fishScale != null)
        {
            _fishScale.ScaleX = 1.12;
            _fishScale.ScaleY = 1.12;
        }
        _resetTimer.Stop();
        _resetTimer.Start();

        // 连击（仅手动敲击累计；自动敲击为机械，不累计）
        int gain = 1;
        if (manual)
        {
            _combo++;
            _comboTimer.Stop();
            _comboTimer.Start();
            gain += Math.Min(10, _combo / 10); // 每 10 连击 +1，封顶 +10
            UpdateCombo();
        }

        // 累计功德并标记待保存（节流写盘）
        _settings.Merit += gain;
        _settings.TodayMerit += gain;
        _dirty = true;

        if (_meritText != null)
            _meritText.Text = StatText();

        // 飘字动画
        SpawnFloat(gain, _combo >= 10);

        // 音效
        AudioManager.PlayTap();

        // 每日目标达成庆祝（当天仅一次）
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        if (_settings.TodayMerit >= DailyGoal && _celebratedDate != today)
        {
            _celebratedDate = today;
            ShowCelebration();
        }

        // 随机偈语（手动敲击时更频繁出现）
        if (_mantraText != null && (manual || _rng.Next(3) == 0))
            _mantraText.Text = _mantras[_rng.Next(_mantras.Count)];
    }

    private void SpawnFloat(int gain, bool high)
    {
        if (_floatCanvas == null) return;
        var tb = new TextBlock
        {
            Text = $"+{gain}",
            FontSize = high ? 24 : 16,
            FontWeight = FontWeight.Bold,
            Foreground = high ? Brush.Parse("#FF8F00") : Brush.Parse("#2E7D32"),
            Opacity = 1
        };
        var left = 70 + _rng.Next(0, 80);
        var top = 150.0;
        Canvas.SetLeft(tb, left);
        Canvas.SetTop(tb, top);
        _floatCanvas.Children.Add(tb);

        var anim = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _floatTimers.Add(anim);
        anim.Tick += (_, _) =>
        {
            top -= 1.4;
            var op = tb.Opacity - 0.02;
            if (op <= 0)
            {
                anim.Stop();
                _floatTimers.Remove(anim);
                _floatCanvas.Children.Remove(tb);
            }
            else
            {
                Canvas.SetTop(tb, top);
                tb.Opacity = op;
            }
        };
        anim.Start();
    }

    private void ShowCelebration()
    {
        if (_tipText == null) return;
        _tipText.Text = Localization.Pick("🎉 功德圆满！", "🎉 Merit fulfilled!");
        _tipText.Opacity = 1;
        _tipTimer.Stop();
        _tipTimer.Start();
    }

    public Control? BuildSettingsPanel()
    {
        var settingsRoot = new StackPanel { Spacing = 10 };

        var header = new TextBlock
        {
            Text = Localization.Pick("自动敲击速度", "Auto Tap Speed"),
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333")
        };
        settingsRoot.Children.Add(header);

        var valueText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#666666"),
            Text = Localization.Pick($"间隔: {_settings.AutoTapMs} ms（越小越快）", $"Interval: {_settings.AutoTapMs} ms (smaller = faster)")
        };
        settingsRoot.Children.Add(valueText);

        var slider = new Slider
        {
            Minimum = 120,
            Maximum = 2000,
            Value = _settings.AutoTapMs,
            Width = 240,
            TickFrequency = 20,
            IsSnapToTickEnabled = false
        };
        slider.ValueChanged += (_, e) =>
        {
            var ms = (int)e.NewValue;
            _settings.AutoTapMs = ms;
            _settings.Save();
            valueText.Text = Localization.Pick($"间隔: {ms} ms（越小越快）", $"Interval: {ms} ms (smaller = faster)");
            if (_autoTapping)
                _autoTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(120, ms));
        };
        settingsRoot.Children.Add(slider);

        var tip = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#999999"),
            TextWrapping = TextWrapping.Wrap,
            Text = Localization.Pick("连击：手动快速敲击可叠加功德倍率（自动敲击不计入连击）。每日目标 108，达成有惊喜。",
                "Combo: rapid manual taps stack a merit bonus (auto tap does not count). Daily goal 108 for a surprise.")
        };
        settingsRoot.Children.Add(tip);

        return settingsRoot;
    }
}
