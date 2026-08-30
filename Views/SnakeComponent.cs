using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using GameIsland.Helpers;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0003-4AAA-8AAA-000000000003", "Snake 贪吃蛇", description: "经典贪吃蛇，吃食物变长，撞墙或撞到自己结束 / Classic snake: eat food to grow; game over on wall or self collision")]
public class SnakeComponent : ComponentBase, IGamePanel
{
    private const int Size = 15;
    private const int CellPx = 13;

    private readonly List<(int x, int y)> _snake = new();
    private (int x, int y) _food;
    private (int dx, int dy) _dir = (0, -1); // 上
    private (int dx, int dy) _pendingDir = (0, -1);
    private int _score;
    private bool _over;
    private readonly DispatcherTimer _timer = new();
    private readonly Border?[] _cells = new Border?[Size * Size];
    private readonly GameSettings _settings = GameSettings.Load();

    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        StartGame();

        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += OnUnloaded;
    }

    private void OnUnloaded(object? sender, System.EventArgs e)
    {
        _timer.Stop();
        this.Unloaded -= OnUnloaded;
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
        restart.Click += (_, _) => StartGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 方向按钮
        var up = MakeDir("↑");
        up.Click += (_, _) => SetDir(0, -1);
        var down = MakeDir("↓");
        down.Click += (_, _) => SetDir(0, 1);
        var left = MakeDir("←");
        left.Click += (_, _) => SetDir(-1, 0);
        var right = MakeDir("→");
        right.Click += (_, _) => SetDir(1, 0);

        var center = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        center.Children.Add(left);
        center.Children.Add(up);
        center.Children.Add(down);
        center.Children.Add(right);
        root.Children.Add(center);

        var board = new Grid
        {
            Width = Size * CellPx + 6,
            Height = Size * CellPx + 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#1B5E20"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", Size))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", Size)))
        };

        for (var i = 0; i < Size * Size; i++)
        {
            var cell = new Border
            {
                Margin = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Background = Brush.Parse("#2E7D32"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _cells[i] = cell;
            Grid.SetRow(cell, i / Size);
            Grid.SetColumn(cell, i % Size);
            board.Children.Add(cell);
        }
        root.Children.Add(board);

        // 触摸：在棋盘上滑动即改变方向
        SwipeInput.Attach(board, dir =>
        {
            switch (dir)
            {
                case SwipeDir.Left: SetDir(-1, 0); break;
                case SwipeDir.Right: SetDir(1, 0); break;
                case SwipeDir.Up: SetDir(0, -1); break;
                case SwipeDir.Down: SetDir(0, 1); break;
            }
        });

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

    private static Button MakeDir(string label) => new()
    {
        Content = label,
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 32,
        Height = 28,
        Background = Brush.Parse("#2E7D32"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void StartGame()
    {
        _snake.Clear();
        var mid = Size / 2;
        _snake.Add((mid, mid));
        _snake.Add((mid, mid + 1));
        _snake.Add((mid, mid + 2));
        _dir = (0, -1);
        _pendingDir = (0, -1);
        _score = 0;
        _over = false;
        SpawnFood();
        _timer.Interval = System.TimeSpan.FromMilliseconds(_settings.SnakeSpeedMs);
        _timer.Start();
        Render();
    }

    private bool SpawnFood()
    {
        var occupied = new HashSet<(int, int)>(_snake);
        var empties = new List<(int, int)>();
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                if (!occupied.Contains((x, y))) empties.Add((x, y));
        if (empties.Count == 0) { _food = (-1, -1); return false; }
        _food = empties[new System.Random().Next(empties.Count)];
        return true;
    }

    private void SetDir(int dx, int dy)
    {
        // 不能直接反向
        if (dx == -_dir.dx && dy == -_dir.dy) return;
        _pendingDir = (dx, dy);
    }

    private void Tick()
    {
        if (_over) return;
        _dir = _pendingDir;
        var head = _snake[0];
        var nx = head.x + _dir.dx;
        var ny = head.y + _dir.dy;

        // 撞墙
        if (nx < 0 || ny < 0 || nx >= Size || ny >= Size) { GameOver(); return; }
        // 撞自己：吃到食物时尾部不移动需检测整条；否则排除即将空出的尾格，避免误判
        var willEat = (nx, ny) == _food;
        var checkCount = willEat ? _snake.Count : _snake.Count - 1;
        for (var bi = 0; bi < checkCount; bi++)
            if (_snake[bi] == (nx, ny)) { GameOver(); return; }

        _snake.Insert(0, (nx, ny));

        if ((nx, ny) == _food)
        {
            _score++;
            AudioManager.PlayScore();
            if (!SpawnFood()) { GameWon(); return; }
        }
        else
        {
            _snake.RemoveAt(_snake.Count - 1);
        }

        Render();
    }

    private void GameOver()
    {
        _over = true;
        _timer.Stop();
        AudioManager.PlayGameOver();
        if (_score > _settings.BestSnakeScore)
        {
            _settings.BestSnakeScore = _score;
            _settings.Save();
        }
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"游戏结束！长度 {_snake.Count}，得分 {_score}。点击「重开」再来。", $"Game over! Length {_snake.Count}, score {_score}. Tap 'Restart' to play again.");
    }

    private void GameWon()
    {
        _over = true;
        _timer.Stop();
        AudioManager.PlayWin();
        if (_score > _settings.BestSnakeScore)
        {
            _settings.BestSnakeScore = _score;
            _settings.Save();
        }
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"🎉 恭喜！吃满了整个地图！长度 {_snake.Count}，得分 {_score}。", $"🎉 You ate the whole map! Length {_snake.Count}, score {_score}.");
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: SetDir(-1, 0); break;
            case Key.Right: SetDir(1, 0); break;
            case Key.Up: SetDir(0, -1); break;
            case Key.Down: SetDir(0, 1); break;
        }
    }

    private void Render()
    {
        for (var i = 0; i < _cells.Length; i++)
            _cells[i]!.Background = Brush.Parse("#2E7D32");

        if (_food.x >= 0)
            _cells[_food.y * Size + _food.x]!.Background = Brush.Parse("#FF5252");

        for (var i = 0; i < _snake.Count; i++)
        {
            var (x, y) = _snake[i];
            _cells[y * Size + x]!.Background = i == 0 ? Brush.Parse("#FFEB3B") : Brush.Parse("#AED581");
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.BestSnakeScore})", $"Score: {_score}  (Best {_settings.BestSnakeScore})");

        if (_statusText != null && !_over)
            _statusText.Text = Localization.Pick("方向键、屏幕按钮或在棋盘上滑动控制方向。", "Use arrow keys, the on-screen buttons, or swipe the board to steer.");
    }

    public Control? BuildSettingsPanel()
    {
        var settingsRoot = new StackPanel { Spacing = 10 };

        var header = new TextBlock
        {
            Text = Localization.Pick("移动速度", "Move Speed"),
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333")
        };
        settingsRoot.Children.Add(header);

        var valueText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#666666"),
            Text = Localization.Pick($"间隔: {_settings.SnakeSpeedMs} ms（越小越快）", $"Interval: {_settings.SnakeSpeedMs} ms (smaller = faster)")
        };
        settingsRoot.Children.Add(valueText);

        var slider = new Slider
        {
            Minimum = 60,
            Maximum = 350,
            Value = _settings.SnakeSpeedMs,
            Width = 240,
            TickFrequency = 10,
            IsSnapToTickEnabled = false
        };
        slider.ValueChanged += (_, e) =>
        {
            var ms = (int)e.NewValue;
            _settings.SnakeSpeedMs = ms;
            _settings.Save();
            valueText.Text = Localization.Pick($"间隔: {ms} ms（越小越快）", $"Interval: {ms} ms (smaller = faster)");
            if (_timer.IsEnabled)
                _timer.Interval = TimeSpan.FromMilliseconds(ms);
        };
        settingsRoot.Children.Add(slider);

        var hint = new TextBlock
        {
            Text = Localization.Pick("提示：拖动滑块实时生效。", "Tip: drag the slider to change speed live."),
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            TextWrapping = TextWrapping.Wrap
        };
        settingsRoot.Children.Add(hint);

        return settingsRoot;
    }
}
