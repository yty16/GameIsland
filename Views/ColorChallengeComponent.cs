using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-000F-4AAA-8AAA-00000000000F",
    "Color Challenge 色觉挑战",
    description: "在相近颜色里找出不同的那格 / Find the tile with a slightly different color")]
public class ColorChallengeComponent : ComponentBase
{
    private const int GridSize = 4;            // 4x4 网格
    private const int CellPx = 38;
    private const int DeltaStart = 60;          // 初始色差
    private const int DeltaMin = 8;             // 色差下限
    private const double DeltaFactor = 0.85;    // 每轮缩小比例

    private readonly Border?[] _cells = new Border?[GridSize * GridSize];
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rand = new();

    private int _baseR, _baseG, _baseB;
    private int _targetIndex;
    private int _delta;
    private int _score;
    private bool _over;

    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        StartRound(true);
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _scoreText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var restart = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => StartRound(true);
        header.Children.Add(restart);
        root.Children.Add(header);

        var board = new Grid
        {
            Width = GridSize * CellPx + 6,
            Height = GridSize * CellPx + 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#222222"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", GridSize))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", GridSize)))
        };

        for (var i = 0; i < GridSize * GridSize; i++)
        {
            var idx = i;
            var cell = new Border
            {
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Background = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            cell.PointerPressed += (_, _) => OnCellPressed(idx);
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
    }

    private void StartRound(bool fullReset)
    {
        if (fullReset)
        {
            _score = 0;
            _delta = DeltaStart;
        }
        _over = false;

        // 随机一个基础 RGB 颜色（避开极端值，保证色差可见且对比正常）
        _baseR = _rand.Next(40, 216);
        _baseG = _rand.Next(40, 216);
        _baseB = _rand.Next(40, 216);

        // 随机选一个"不同格"
        _targetIndex = _rand.Next(GridSize * GridSize);

        Render();
    }

    private void OnCellPressed(int index)
    {
        if (_over) return;

        if (index == _targetIndex)
        {
            // 答对
            _score++;
            _delta = Math.Max(DeltaMin, (int)(_delta * DeltaFactor));
            StartRound(false);
        }
        else
        {
            // 点错 -> 游戏结束
            GameOver();
        }
    }

    private void GameOver()
    {
        _over = true;
        var record = _settings.UpdateBest("color", _score);
        _settings.Save();
        if (_statusText != null)
            _statusText.Text = record
                ? Localization.Pick($"游戏结束！本局得分 {_score}，刷新最高纪录！点击「重开」再来。", $"Game over! Score this round {_score}, new record! Tap 'Restart' to play again.")
                : Localization.Pick($"游戏结束！本局得分 {_score}。点击「重开」再来。", $"Game over! Score this round {_score}. Tap 'Restart' to play again.");
        if (_scoreText != null)
            _scoreText.Text = ScoreString();
    }

    private string ScoreString() =>
        Localization.Pick($"得分: {_score}  最高: {_settings.GetBest("color")}", $"Score: {_score}  Best: {_settings.GetBest("color")}");

    private void Render()
    {
        // 选一个通道对"不同格"施加 ±delta
        var channel = _rand.Next(3);
        var sign = _rand.Next(2) == 0 ? 1 : -1;

        for (var i = 0; i < _cells.Length; i++)
        {
            int r = _baseR, g = _baseG, b = _baseB;
            if (i == _targetIndex)
            {
                switch (channel)
                {
                    case 0: r = Clamp(_baseR + sign * _delta); break;
                    case 1: g = Clamp(_baseG + sign * _delta); break;
                    default: b = Clamp(_baseB + sign * _delta); break;
                }
            }
            _cells[i]!.Background = Brush.Parse($"#{r:X2}{g:X2}{b:X2}");
        }

        if (_scoreText != null)
            _scoreText.Text = ScoreString();

        if (_statusText != null && !_over)
            _statusText.Text = Localization.Pick($"找出颜色不同的那格（难度 delta={_delta}）。", $"Find the tile with a different color (difficulty delta={_delta}).");
    }

    private static int Clamp(int v) => v<0 ? 0 : v>255 ? 255 : v;
}
