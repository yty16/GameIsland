using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0007-4AAA-8AAA-000000000007",
    "Whack-a-Mole 打地鼠",
    description: "30 秒限时，敲掉冒头的地鼠 / 30-second timer; whack the moles that pop up")]
public class WhackMoleComponent : ComponentBase
{
    private const int GridSize = 3;
    private const int CellCount = GridSize * GridSize;
    private const int GameSeconds = 30;
    private const int MoleLifetimeMs = 800;
    private const int ScorePerMole = 10;

    private readonly Border?[] _cells = new Border?[CellCount];
    private readonly TextBlock?[] _moleTexts = new TextBlock?[CellCount];
    private readonly HashSet<int> _activeMoles = new();
    private readonly Dictionary<int, DispatcherTimer> _moleTimers = new();

    private readonly DispatcherTimer _countdownTimer = new();
    private readonly DispatcherTimer _spawnTimer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private int _score;
    private int _timeLeft;
    private bool _playing;

    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private Button? _startButton;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();

        _countdownTimer.Tick += (_, _) => CountdownTick();
        _spawnTimer.Tick += (_, _) => SpawnTick();

        this.Unloaded += (_, _) => StopAll();
    }

    private void StopAll()
    {
        _countdownTimer.Stop();
        _spawnTimer.Stop();
        foreach (var t in _moleTimers.Values)
            t.Stop();
        _moleTimers.Clear();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部：分数 + 剩余时间 + 开始/重开 按钮
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        _startButton = new Button
        {
            Content = Localization.Pick("开始", "Start"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        _startButton.Click += (_, _) => StartGame();
        header.Children.Add(_startButton);
        root.Children.Add(header);

        // 3x3 地洞网格
        var board = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            RowDefinitions = new RowDefinitions("* * *"),
            ColumnDefinitions = new ColumnDefinitions("* * *"),
            Width = 240,
            Height = 240
        };

        for (var i = 0; i < CellCount; i++)
        {
            var cell = new Border
            {
                Margin = new Thickness(6),
                CornerRadius = new CornerRadius(12),
                Background = Brush.Parse("#6D4C41"), // 洞
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = new Cursor(StandardCursorType.Hand)
            };

            var txt = new TextBlock
            {
                FontSize = 26,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Text = "🐹",
                IsVisible = false
            };
            cell.Child = txt;
            _moleTexts[i] = txt;

            var captured = i;
            cell.PointerPressed += (_, _) => OnCellPressed(captured);

            _cells[i] = cell;
            Grid.SetRow(cell, i / GridSize);
            Grid.SetColumn(cell, i % GridSize);
            board.Children.Add(cell);
        }
        root.Children.Add(board);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
        UpdateHud();
        if (_statusText != null)
            _statusText.Text = Localization.Pick("点击「开始」来一局。", "Tap 'Start' to begin a round.");
    }

    private void StartGame()
    {
        // 清理上一局残留
        StopAll();
        _activeMoles.Clear();
        for (var i = 0; i < CellCount; i++)
            HideMole(i);

        _score = 0;
        _timeLeft = GameSeconds;
        _playing = true;

        if (_startButton != null)
        {
            _startButton.Content = Localization.Pick("重开", "Restart");
            _startButton.IsEnabled = false;
        }

        _countdownTimer.Interval = TimeSpan.FromMilliseconds(1000);
        _countdownTimer.Start();

        ScheduleNextSpawn();
        UpdateHud();
        if (_statusText != null)
            _statusText.Text = Localization.Pick("敲掉冒头的地鼠！", "Whack the moles that pop up!");
    }

    private void ScheduleNextSpawn()
    {
        var rnd = new Random();
        var delay = rnd.Next(600, 1001); // 600-1000ms
        _spawnTimer.Interval = TimeSpan.FromMilliseconds(delay);
        _spawnTimer.Start();
    }

    private void SpawnTick()
    {
        _spawnTimer.Stop();
        if (!_playing) return;

        // 收集空闲格子
        var empties = new List<int>();
        for (var i = 0; i < CellCount; i++)
            if (!_activeMoles.Contains(i)) empties.Add(i);

        if (empties.Count > 0)
        {
            var rnd = new Random();
            var idx = empties[rnd.Next(empties.Count)];
            ShowMole(idx);
        }

        if (_playing)
            ScheduleNextSpawn();
    }

    private void ShowMole(int idx)
    {
        _activeMoles.Add(idx);
        if (_cells[idx] != null)
            _cells[idx]!.Background = Brush.Parse("#8D6E63"); // 洞口变亮表示有地鼠
        if (_moleTexts[idx] != null)
            _moleTexts[idx]!.IsVisible = true;

        // 每个地鼠独立的存活计时器：约 800ms 后未敲则消失
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(MoleLifetimeMs) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            HideMole(idx);
            _moleTimers.Remove(idx);
        };
        _moleTimers[idx] = t;
        t.Start();
    }

    private void HideMole(int idx)
    {
        if (!_activeMoles.Contains(idx) && _moleTimers.ContainsKey(idx) == false) return;
        _activeMoles.Remove(idx);
        if (_moleTimers.TryGetValue(idx, out var t))
        {
            t.Stop();
            _moleTimers.Remove(idx);
        }
        if (_cells[idx] != null)
            _cells[idx]!.Background = Brush.Parse("#6D4C41"); // 恢复为洞
        if (_moleTexts[idx] != null)
            _moleTexts[idx]!.IsVisible = false;
    }

    private void OnCellPressed(int idx)
    {
        if (!_playing) return;
        if (!_activeMoles.Contains(idx)) return; // 点到空洞：忽略，不扣分

        _score += ScorePerMole;
        HideMole(idx);
        AudioManager.PlayScore();
        UpdateHud();
    }

    private void CountdownTick()
    {
        _timeLeft--;
        if (_timeLeft <= 0)
        {
            _timeLeft = 0;
            UpdateHud();
            EndGame();
            return;
        }
        UpdateHud();
    }

    private void EndGame()
    {
        _playing = false;
        _countdownTimer.Stop();
        _spawnTimer.Stop();
        AudioManager.PlayGameOver();

        // 清掉所有仍在场上的地鼠
        foreach (var idx in new List<int>(_activeMoles))
            HideMole(idx);
        foreach (var t in _moleTimers.Values)
            t.Stop();
        _moleTimers.Clear();

        var best = _settings.GetBest("mole");
        var isNew = _settings.UpdateBest("mole", _score);
        if (isNew)
            _settings.Save();

        if (_startButton != null)
            _startButton.IsEnabled = true;

        if (_statusText != null)
            _statusText.Text = isNew
                ? Localization.Pick($"本局得分 {_score}（最高 {_settings.GetBest("mole")}）— 新纪录！", $"Score this round {_score} (Best {_settings.GetBest("mole")}) — New record!")
                : Localization.Pick($"本局得分 {_score}（最高 {_settings.GetBest("mole")}）", $"Score this round {_score} (Best {_settings.GetBest("mole")})");
    }

    private void UpdateHud()
    {
        if (_scoreText != null)
            _scoreText.Text = _playing
                ? Localization.Pick($"得分: {_score}   剩余 {_timeLeft} 秒", $"Score: {_score}   {_timeLeft}s left")
                : Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("mole")})", $"Score: {_score}  (Best {_settings.GetBest("mole")})");
    }
}
