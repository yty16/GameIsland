using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0019-4AAA-8AAA-000000000019", "Simon 记忆颜色序列", description: "复现越来越长的颜色序列 / Repeat the increasingly long color sequence")]
public class SimonComponent : ComponentBase
{
    // 四个 pad 的常态颜色
    private static readonly string[] PadColors =
    {
        "#E53935", // 红
        "#43A047", // 绿
        "#1E88E5", // 蓝
        "#FDD835"  // 黄
    };

    // 四个 pad 的高亮颜色 (更亮)
    private static readonly string[] PadLitColors =
    {
        "#FF8A80",
        "#A5D6A7",
        "#90CAF9",
        "#FFF59D"
    };

    private const int LitMs = 400;
    private const int GapMs = 200;

    private readonly List<int> _sequence = new(); // 当前完整序列 (0-3)
    private int _playerIndex;                      // 玩家已点到的位置
    private int _round;                            // 当前轮数 (序列长度)
    private bool _playing;                         // 是否处于播放中
    private bool _active;                          // 是否已开始一局
    private bool _over;                            // 是否本局结束

    private readonly DispatcherTimer _timer = new();
    private readonly DispatcherTimer _playTimer = new();
    private int _playStep;                         // 播放进度
    private int _litPad = -1;                      // 当前高亮的 pad (-1 无)

    private readonly Border?[] _pads = new Border?[4];
    private readonly GameSettings _settings = GameSettings.Load();

    private TextBlock? _roundText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        _playTimer.Tick += (_, _) => PlayTick();

        this.Focusable = true;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { _timer.Stop(); _playTimer.Stop(); };
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _roundText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_roundText);

        var startBtn = new Button
        {
            Content = Localization.Pick("开始/重开", "Start/Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        startBtn.Click += (_, _) => StartGame();
        header.Children.Add(startBtn);
        root.Children.Add(header);

        var grid = new Grid
        {
            Width = 200,
            Height = 200,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            RowDefinitions = new RowDefinitions("* *"),
            ColumnDefinitions = new ColumnDefinitions("* *"),
            Background = Brush.Parse("#222222")
        };

        for (var i = 0; i < 4; i++)
        {
            var pad = new Border
            {
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(8),
                Background = Brush.Parse(PadColors[i]),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            var idx = i;
            pad.PointerPressed += (_, _) => OnPadPressed(idx);
            _pads[i] = pad;
            Grid.SetRow(pad, i / 2);
            Grid.SetColumn(pad, i % 2);
            grid.Children.Add(pad);
        }
        root.Children.Add(grid);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
        RefreshHeader();
    }

    private void StartGame()
    {
        _timer.Stop();
        _playTimer.Stop();
        _sequence.Clear();
        _playerIndex = 0;
        _round = 0;
        _over = false;
        _active = true;
        UnlitAll();
        AddColor(); // 第一轮 1 个颜色
        Render();
        PlaySequence();
    }

    private void AddColor()
    {
        _round++;
        _sequence.Add(new Random().Next(4));
    }

    // 用 _playTimer 调度序列播放
    private void PlaySequence()
    {
        _playing = true;
        _playStep = 0;
        if (_statusText != null) _statusText.Text = Localization.Pick("观看…", "Watch…");
        // 开始播放前稍作停顿
        _playTimer.Interval = System.TimeSpan.FromMilliseconds(GapMs);
        _playTimer.Start();
    }

    private void PlayTick()
    {
        // 奇数步：点亮当前 pad；偶数步：熄灭并前进一步
        if (_playStep % 2 == 0)
        {
            if (_playStep / 2 >= _sequence.Count)
            {
                // 全部播放完毕
                _playTimer.Stop();
                _playing = false;
                UnlitAll();
                _playerIndex = 0;
                if (_statusText != null) _statusText.Text = Localization.Pick("该你了", "Your turn");
                return;
            }
            var pad = _sequence[_playStep / 2];
            Lit(pad);
            _playTimer.Interval = System.TimeSpan.FromMilliseconds(LitMs);
        }
        else
        {
            UnlitAll();
            _playTimer.Interval = System.TimeSpan.FromMilliseconds(GapMs);
        }
        _playStep++;
    }

    private void OnPadPressed(int index)
    {
        if (!_active || _over || _playing) return; // 播放中/未开始/已结束忽略点击

        // 键盘或鼠标点击：先高亮反馈
        Lit(index);
        _timer.Interval = System.TimeSpan.FromMilliseconds(150);
        if (!_timer.IsEnabled) _timer.Start();

        if (index == _sequence[_playerIndex])
        {
            // 点对了
            _playerIndex++;
            if (_playerIndex >= _sequence.Count)
            {
                // 整轮复现正确 -> 进入下一轮
                AddColor();
                Render();
                PlaySequence();
            }
        }
        else
        {
            // 点错 -> 游戏结束
            GameOver();
        }
    }

    private void Tick()
    {
        // 仅用于点击后的短暂高亮熄灭
        _timer.Stop();
        UnlitAll();
    }

    private void GameOver()
    {
        _over = true;
        _playing = false;
        _playTimer.Stop();
        _timer.Stop();
        UnlitAll();

        if (_settings.UpdateBest("simon", _round))
        {
            _settings.Save();
        }
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"错误！到达第 {_round} 轮。点击「开始/重开」再来。", $"Wrong! You reached round {_round}. Tap 'Start/Restart' to try again.");
        RefreshHeader();
    }

    private void Lit(int index)
    {
        _litPad = index;
        if (_pads[index] != null)
        {
            _pads[index]!.Background = Brush.Parse(PadLitColors[index]);
            _pads[index]!.BorderThickness = new Thickness(3);
            _pads[index]!.BorderBrush = Brushes.White;
        }
    }

    private void UnlitAll()
    {
        _litPad = -1;
        for (var i = 0; i < 4; i++)
        {
            if (_pads[i] == null) continue;
            _pads[i]!.Background = Brush.Parse(PadColors[i]);
            _pads[i]!.BorderThickness = new Thickness(0);
            _pads[i]!.BorderBrush = null;
        }
    }

    private void Render()
    {
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        if (_roundText != null)
            _roundText.Text = Localization.Pick($"第 {_round} 轮  (最佳 {_settings.GetBest("simon")})", $"Round {_round}  (Best {_settings.GetBest("simon")})");
    }
}
