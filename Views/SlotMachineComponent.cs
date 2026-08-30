using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using System;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0028-4AAA-8AAA-000000000028",
    "老虎机",
    description: "三轴滚动图标，凑三连中奖")]
public class SlotMachineComponent : ComponentBase
{
    private static readonly string[] Symbols = { "🍒", "🍋", "🔔", "⭐", "7" };

    private static readonly IBrush AccentBrush = Brush.Parse("#1565C0");
    private static readonly IBrush ReelBg = Brush.Parse("#FFFFFF");
    private static readonly IBrush ReelBorder = Brush.Parse("#90CAF9");
    private static readonly IBrush WinBrush = Brush.Parse("#C62828");
    private static readonly IBrush NormalBrush = Brush.Parse("#555555");
    private static readonly IBrush DimBrush = Brush.Parse("#888888");

    private readonly Random _rng = new();
    private readonly DispatcherTimer _timer = new();
    private readonly TextBlock?[] _reels = new TextBlock?[3];
    private readonly int[] _final = new int[3];
    private readonly int[] _stopAt = new int[3];
    private readonly bool[] _stopped = new bool[3];

    private int _credits = 100;
    private int _tick;
    private int _stoppedCount;
    private bool _spinning;

    private Button? _spinButton;
    private TextBlock? _creditText;
    private TextBlock? _resultText;

    public SlotMachineComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => _timer.Stop();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(60);
        _timer.Tick += (_, _) => Tick();
        Render();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(10) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _creditText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = NormalBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_creditText);

        _spinButton = new Button
        {
            Content = "抽奖 (Space)",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(10, 4),
            Background = AccentBrush,
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(5)
        };
        _spinButton.Click += (_, _) => Spin();
        header.Children.Add(_spinButton);

        var reset = new Button
        {
            Content = "重置",
            FontSize = 11,
            Padding = new Thickness(8, 4),
            Background = Brush.Parse("#ECEFF1"),
            Foreground = NormalBrush,
            CornerRadius = new CornerRadius(5)
        };
        reset.Click += (_, _) => ResetCredits();
        header.Children.Add(reset);
        root.Children.Add(header);

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 4)
        };
        for (var i = 0; i < 3; i++)
        {
            var box = new Border
            {
                Width = 56,
                Height = 56,
                Background = ReelBg,
                BorderBrush = ReelBorder,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var tb = new TextBlock
            {
                Text = Symbols[0],
                FontSize = 30,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            box.Child = tb;
            _reels[i] = tb;
            row.Children.Add(box);
        }
        root.Children.Add(row);

        _resultText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = DimBrush,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_resultText);

        Content = root;
    }

    private void Spin()
    {
        if (_spinning || _credits <= 0) return;

        AudioManager.PlayMove();
        _credits--;
        _spinning = true;
        _tick = 0;
        _stoppedCount = 0;
        for (var i = 0; i < 3; i++)
        {
            _final[i] = _rng.Next(Symbols.Length);
            _stopAt[i] = 12 + i * 8; // 三轴依次停下
            _stopped[i] = false;
        }
        if (_spinButton != null) _spinButton.IsEnabled = false;
        if (_resultText != null)
        {
            _resultText.Text = "滚动中...";
            _resultText.Foreground = DimBrush;
        }
        _timer.Start();
        Render();
    }

    private void Tick()
    {
        _tick++;
        for (var i = 0; i < 3; i++)
        {
            if (_tick >= _stopAt[i])
            {
                if (_reels[i] != null) _reels[i]!.Text = Symbols[_final[i]];
                if (!_stopped[i])
                {
                    _stopped[i] = true;
                    _stoppedCount++;
                }
            }
            else if (_reels[i] != null)
            {
                _reels[i]!.Text = Symbols[_rng.Next(Symbols.Length)];
            }
        }

        if (_stoppedCount >= 3)
        {
            _timer.Stop();
            _spinning = false;
            if (_spinButton != null) _spinButton.IsEnabled = _credits > 0;
            Evaluate();
        }
    }

    private void Evaluate()
    {
        var a = _final[0];
        var b = _final[1];
        var c = _final[2];
        int win;
        string msg;
        if (a == b && b == c)
        {
            win = 50;
            msg = "🎉 中奖! 三连大奖 +50";
        }
        else if (a == b || b == c || a == c)
        {
            win = 5;
            msg = "不错! 两连小奖 +5";
        }
        else
        {
            win = 0;
            msg = "差一点，再试一次";
        }
        _credits += win;
        if (win >= 50) AudioManager.PlayWin();
        else if (win > 0) AudioManager.PlayScore();
        if (_resultText != null)
        {
            _resultText.Text = msg;
            _resultText.Foreground = win > 0 ? WinBrush : DimBrush;
        }
        Render();
    }

    private void ResetCredits()
    {
        if (_spinning) return;
        _credits = 100;
        if (_spinButton != null) _spinButton.IsEnabled = true;
        if (_resultText != null)
        {
            _resultText.Text = "已重置 100 币";
            _resultText.Foreground = DimBrush;
        }
        Render();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space || e.Key == Key.Enter)
        {
            e.Handled = true;
            Spin();
        }
    }

    private void Render()
    {
        if (_creditText != null)
            _creditText.Text = $"积分: {_credits}";
        if (_spinButton != null && !_spinning)
            _spinButton.IsEnabled = _credits > 0;
    }
}
