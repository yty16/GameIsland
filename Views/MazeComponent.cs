using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Helpers;
using GameIsland.Models;
using System;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0014-4AAA-8AAA-000000000014", "Maze 迷宫探险",
    description: "走出随机迷宫，关卡递进，带寻路提示与计时 / Navigate a random maze; levels progress with path hint and timer")]
public class MazeComponent : ComponentBase
{
    // 单元格墙结构：上、右、下、左
    private struct Cell
    {
        public bool Top, Right, Bottom, Left;
    }

    private const int StartN = 8;      // 第 1 关尺寸
    private const int MaxN = 16;       // 尺寸上限
    private const double TargetBoard = 360; // 棋盘目标像素
    private const int WallPx = 3;      // 墙厚

    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rng = new();
    private readonly DispatcherTimer _timer = new();

    // 每关固定种子 → 同一关卡每次生成相同迷宫（固定路线）
    private static readonly int[] LevelSeeds =
    {
        42,     // 第1关 8×8
        137,    // 第2关 10×10
        256,    // 第3关 12×12
        503,    // 第4关 14×14
        997,    // 第5关 16×16
        2041,   // 第6关 16×16
        4093,   // 第7关 16×16
        8191,   // 第8关+ 16×16
    };

    private int _level = 1;
    private int _n = StartN;
    private int _cell = 22;            // 每格像素（随关卡变化）
    private int _steps;                // 本关步数
    private int _clears;               // 累计通关数
    private int _score;                // 累计得分
    private (int x, int y) _player;    // 逻辑位置
    private double _rx, _ry;           // 渲染位置（缓动）
    private Cell[] _grid = Array.Empty<Cell>();

    private TextBlock? _headerText;
    private TextBlock? _statusText;
    private Canvas? _canvas;
    private Grid? _boardWrap;
    private Grid? _overlay;
    private Button? _hintBtn;

    private bool _started;             // 是否已按开始
    private bool _running;             // 计时是否在跑（弹窗时暂停）
    private bool _won;                 // 本关是否已通关（等待弹窗）
    private bool _showHint;
    private List<(int x, int y)>? _hintPath;

    private double _levelMs;           // 本关用时
    private double _totalMs;           // 总用时
    private DateTime _lastTick = DateTime.Now;

    private int _bumpTicks;            // 撞墙红闪
    private int _winFlash;             // 终点闪光
    private readonly List<(string text, double rx, double ry, int age)> _floats = new();

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(33);
        _timer.Tick += (_, _) => Tick();
        _lastTick = DateTime.Now;
        NewLevel();
        _timer.Start();
        ShowStartOverlay();
    }

    // ---------- UI ----------
    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部信息 + 按钮
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 2) };
        _headerText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_headerText);

        header.Children.Add(MakeBtn(Localization.Pick("重开", "Restart"), "#E3F2FD", OnRestartClick));
        header.Children.Add(MakeBtn(Localization.Pick("换迷宫", "New Maze"), "#E8F5E9", OnChangeMaze));
        _hintBtn = MakeBtn(Localization.Pick("提示", "Hint"), "#FFF3E0", ToggleHint);
        header.Children.Add(_hintBtn);
        root.Children.Add(header);

        // 屏幕方向按钮
        var up = MakeDir("↑"); up.Click += (_, _) => Move(0, -1);
        var down = MakeDir("↓"); down.Click += (_, _) => Move(0, 1);
        var left = MakeDir("←"); left.Click += (_, _) => Move(-1, 0);
        var right = MakeDir("→"); right.Click += (_, _) => Move(1, 0);
        var pad = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        pad.Children.Add(left); pad.Children.Add(up); pad.Children.Add(down); pad.Children.Add(right);
        root.Children.Add(pad);

        // 迷宫棋盘容器（Canvas + 覆盖弹窗）
        _boardWrap = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#FAFAFA")
        };
        _canvas = new Canvas { ClipToBounds = true, Background = Brush.Parse("#F5F5F0") };
        _boardWrap.Children.Add(_canvas);

        _overlay = new Grid
        {
            Background = Brush.Parse("#000000"),
            Opacity = 0.82,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _boardWrap.Children.Add(_overlay);
        root.Children.Add(_boardWrap);

        // 触摸滑动控制
        SwipeInput.Attach(_canvas, dir =>
        {
            switch (dir)
            {
                case SwipeDir.Left: Move(-1, 0); break;
                case SwipeDir.Right: Move(1, 0); break;
                case SwipeDir.Up: Move(0, -1); break;
                case SwipeDir.Down: Move(0, 1); break;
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
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
    }

    private static Button MakeBtn(string label, string bg, Action onClick)
    {
        var b = new Button
        {
            Content = label,
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse(bg),
            CornerRadius = new CornerRadius(4)
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private static Button MakeDir(string label) => new()
    {
        Content = label,
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 40,
        Height = 34,
        Padding = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        Background = Brush.Parse("#455A64"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    // ---------- 关卡生成 ----------
    private void NewLevel()
    {
        _n = Math.Min(StartN + (_level - 1) * 2, MaxN);
        _cell = Math.Clamp((int)(TargetBoard / _n), 10, 30);
        _steps = 0;
        _levelMs = 0;
        _player = (0, 0);
        _rx = 0; _ry = 0;
        _won = false;
        _showHint = false;
        _hintPath = null;
        _floats.Clear();
        _bumpTicks = 0;
        _winFlash = 0;
        GenerateMaze();
        Render();
    }

    // 递归回溯生成完美迷宫，再编织(braid)去除死胡同
    private void GenerateMaze()
    {
        _grid = new Cell[_n * _n];
        // 关键修复：所有墙默认 true（有墙），OpenWall 设 false（打通）
        for (var i = 0; i < _grid.Length; i++)
            _grid[i] = new Cell { Top = true, Right = true, Bottom = true, Left = true };

        // 每关用固定种子 → 固定路线
        var seedIdx = Math.Min(_level - 1, LevelSeeds.Length - 1);
        var mazeRng = new Random(LevelSeeds[seedIdx]);

        var visited = new bool[_n, _n];
        var stack = new Stack<(int x, int y)>();
        visited[0, 0] = true;
        stack.Push((0, 0));

        var dirs = new[]
        {
            (0, -1, nameof(Cell.Top), nameof(Cell.Bottom)),
            (0,  1, nameof(Cell.Bottom), nameof(Cell.Top)),
            (-1, 0, nameof(Cell.Left), nameof(Cell.Right)),
            (1,  0, nameof(Cell.Right), nameof(Cell.Left)),
        };

        while (stack.Count > 0)
        {
            var (x, y) = stack.Peek();
            var candidates = new List<(int nx, int ny, int d)>();
            for (var d = 0; d < dirs.Length; d++)
            {
                var nx = x + dirs[d].Item1;
                var ny = y + dirs[d].Item2;
                if (nx >= 0 && ny >= 0 && nx < _n && ny < _n && !visited[nx, ny])
                    candidates.Add((nx, ny, d));
            }

            if (candidates.Count == 0) { stack.Pop(); continue; }

            var pick = candidates[mazeRng.Next(candidates.Count)];
            var curWall = dirs[pick.d].Item3;
            var nbWall = dirs[pick.d].Item4;

            ref var cur = ref _grid[y * _n + x];
            ref var nb = ref _grid[pick.ny * _n + pick.nx];
            OpenWall(ref cur, curWall);
            OpenWall(ref nb, nbWall);

            visited[pick.nx, pick.ny] = true;
            stack.Push((pick.nx, pick.ny));
        }

        Braid(mazeRng); // 去除死胡同，保证无 bug 的连通性
    }

    private static void OpenWall(ref Cell c, string wall)
    {
        if (wall == nameof(Cell.Top)) c.Top = false;
        else if (wall == nameof(Cell.Bottom)) c.Bottom = false;
        else if (wall == nameof(Cell.Left)) c.Left = false;
        else if (wall == nameof(Cell.Right)) c.Right = false;
    }

    // 编织：把所有死胡同（仅 1 个出口）再打通一面墙形成回路，消除死胡同
    private void Braid(Random mazeRng)
    {
        for (var y = 0; y < _n; y++)
        {
            for (var x = 0; x < _n; x++)
            {
                var c = _grid[y * _n + x];
                var open = (c.Top ? 0 : 1) + (c.Bottom ? 0 : 1) + (c.Left ? 0 : 1) + (c.Right ? 0 : 1);
                if (open != 1) continue;

                var closed = new List<(int nx, int ny, string curWall, string nbWall)>();
                if (y > 0 && c.Top) closed.Add((x, y - 1, nameof(Cell.Top), nameof(Cell.Bottom)));
                if (y < _n - 1 && c.Bottom) closed.Add((x, y + 1, nameof(Cell.Bottom), nameof(Cell.Top)));
                if (x > 0 && c.Left) closed.Add((x - 1, y, nameof(Cell.Left), nameof(Cell.Right)));
                if (x < _n - 1 && c.Right) closed.Add((x + 1, y, nameof(Cell.Right), nameof(Cell.Left)));
                if (closed.Count == 0) continue;

                var pick = closed[mazeRng.Next(closed.Count)];
                ref var cur = ref _grid[y * _n + x];
                ref var nb = ref _grid[pick.ny * _n + pick.nx];
                OpenWall(ref cur, pick.curWall);
                OpenWall(ref nb, pick.nbWall);
            }
        }
    }

    // 寻路提示：BFS 最短路径
    private List<(int x, int y)> FindPath()
    {
        var prev = new(int x, int y)?[_n * _n];
        var seen = new bool[_n, _n];
        var q = new Queue<(int x, int y)>();
        q.Enqueue((0, 0));
        seen[0, 0] = true;
        while (q.Count > 0)
        {
            var (x, y) = q.Dequeue();
            if (x == _n - 1 && y == _n - 1) break;
            foreach (var (nx, ny) in Neighbors(x, y))
            {
                if (!seen[nx, ny])
                {
                    seen[nx, ny] = true;
                    prev[ny * _n + nx] = (x, y);
                    q.Enqueue((nx, ny));
                }
            }
        }
        var path = new List<(int x, int y)>();
        var cur = (_n - 1, _n - 1);
        while (true)
        {
            path.Add(cur);
            var p = prev[cur.Item2 * _n + cur.Item1];
            if (p == null) break;
            cur = p.Value;
        }
        path.Reverse();
        return path;
    }

    private IEnumerable<(int x, int y)> Neighbors(int x, int y)
    {
        var c = _grid[y * _n + x];
        if (!c.Top && y > 0) yield return (x, y - 1);
        if (!c.Bottom && y < _n - 1) yield return (x, y + 1);
        if (!c.Left && x > 0) yield return (x - 1, y);
        if (!c.Right && x < _n - 1) yield return (x + 1, y);
    }

    // ---------- 移动 ----------
    private void Move(int dx, int dy)
    {
        if (!_started || _won || _overlay!.IsVisible) return;
        var (px, py) = _player;
        var (nx, ny) = (px + dx, py + dy);
        if (nx < 0 || ny < 0 || nx >= _n || ny >= _n) return;

        var c = _grid[py * _n + px];
        if (dx == 1 && c.Right) { Bump(); return; }
        if (dx == -1 && c.Left) { Bump(); return; }
        if (dy == 1 && c.Bottom) { Bump(); return; }
        if (dy == -1 && c.Top) { Bump(); return; }

        _player = (nx, ny);
        _steps++;
        AudioManager.PlayStep();

        if (nx == _n - 1 && ny == _n - 1)
        {
            Win();
            return;
        }
        if (_statusText != null)
            _statusText.Text = Localization.Pick("走到右下角红色出口即可通关。", "Reach the red exit at the bottom-right to clear the level.");
    }

    private void Bump()
    {
        _bumpTicks = 6;
        AudioManager.PlayBump();
    }

    private void Win()
    {
        _won = true;
        _running = false;
        var cleared = _level;
        var gained = Math.Max(10, 300 - (int)(_levelMs / 10) - _steps * 3);
        _score += gained;
        _clears++;
        _level++;
        if (_settings.UpdateBest("maze", _level)) _settings.Save();
        if (_settings.UpdateBest("maze_score", _score)) _settings.Save();

        AudioManager.PlayWin();
        _winFlash = 22;
        _floats.Add((Localization.Pick($"+{gained}", $"+{gained}"), _n - 1, _n - 1, 0));
        ShowClearOverlay(cleared, gained);
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
        }
    }

    // ---------- 按钮动作 ----------
    private void OnRestartClick() => ShowResetOverlay();

    private void OnChangeMaze()
    {
        if (!_started) return;
        _showHint = false; _hintPath = null;
        NewLevel();
        _running = true;
        if (_statusText != null)
            _statusText.Text = Localization.Pick("已生成新迷宫，继续挑战！", "A new maze is generated, keep going!");
    }

    private void ToggleHint()
    {
        if (!_started || _won || _overlay!.IsVisible) return;
        if (_showHint) { _showHint = false; _hintPath = null; }
        else { _hintPath = FindPath(); _showHint = true; }
    }

    // ---------- 弹窗 ----------
    private void ShowStartOverlay()
    {
        _overlay!.Children.Clear();
        var sp = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock
        {
            Text = Localization.Pick("迷宫探险", "Maze Adventure"),
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = Localization.Pick("方向键 / 屏幕按钮 / 滑动控制移动，走到红色出口通关。点「提示」显示最优路线。",
                "Arrow keys / on-screen buttons / swipe to move. Reach the red exit. Tap 'Hint' for the optimal route."),
            FontSize = 12,
            Foreground = Brush.Parse("#CCCCCC"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var start = MakeBtn(Localization.Pick("开始游戏", "Start Game"), "#C8E6C9", StartGame);
        start.FontSize = 14; start.Padding = new Thickness(14, 6);
        sp.Children.Add(start);
        _overlay.Children.Add(sp);
        _overlay.IsVisible = true;
    }

    private void StartGame()
    {
        _started = true;
        _running = true;
        _lastTick = DateTime.Now;
        _overlay!.IsVisible = false;
        if (_statusText != null)
            _statusText.Text = Localization.Pick("用方向键或屏幕按钮，沿通道走到右下角红色出口。", "Use arrow keys or buttons to reach the red exit at bottom-right.");
    }

    private void ShowClearOverlay(int cleared, int gained)
    {
        _overlay!.Children.Clear();
        var sp = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock
        {
            Text = Localization.Pick($"第 {cleared} 关通关！", $"Level {cleared} cleared!"),
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = Localization.Pick($"用时 {Fmt(_levelMs)}　本关 +{gained} 分　累计 {_score} 分",
                $"Time {Fmt(_levelMs)}  +{gained} this level  Total {_score}"),
            FontSize = 12,
            Foreground = Brush.Parse("#CCCCCC"),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        var next = MakeBtn(Localization.Pick("下一关", "Next Level"), "#C8E6C9", NextLevel);
        next.FontSize = 13; next.Padding = new Thickness(12, 6);
        var restart = MakeBtn(Localization.Pick("重开", "Restart"), "#FFCDD2", () => DoRestart());
        restart.FontSize = 13; restart.Padding = new Thickness(12, 6);
        row.Children.Add(next); row.Children.Add(restart);
        sp.Children.Add(row);
        _overlay.Children.Add(sp);
        _overlay.IsVisible = true;
    }

    private void NextLevel()
    {
        NewLevel();
        _running = true;
        _lastTick = DateTime.Now;
        _overlay!.IsVisible = false;
    }

    private void ShowResetOverlay()
    {
        _overlay!.Children.Clear();
        var sp = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock
        {
            Text = Localization.Pick("确定重置全部进度？", "Reset all progress?"),
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        var yes = MakeBtn(Localization.Pick("确定", "Confirm"), "#C8E6C9", () => DoRestart());
        yes.FontSize = 13; yes.Padding = new Thickness(12, 6);
        var no = MakeBtn(Localization.Pick("取消", "Cancel"), "#FFCDD2", () => { if (_started) _overlay!.IsVisible = false; else ShowStartOverlay(); });
        no.FontSize = 13; no.Padding = new Thickness(12, 6);
        row.Children.Add(yes); row.Children.Add(no);
        sp.Children.Add(row);
        _overlay.Children.Add(sp);
        _overlay.IsVisible = true;
    }

    private void DoRestart()
    {
        _level = 1;
        _score = 0;
        _clears = 0;
        _totalMs = 0;
        _started = false;
        NewLevel();
        ShowStartOverlay();
    }

    // ---------- 主循环 ----------
    private void Tick()
    {
        var now = DateTime.Now;
        var dt = (now - _lastTick).TotalMilliseconds;
        _lastTick = now;
        if (dt < 0) dt = 0;
        if (dt > 200) dt = 200;
        if (_running && !_won && _started) { _levelMs += dt; _totalMs += dt; }

        // 缓动玩家位置
        _rx += (_player.x - _rx) * 0.35;
        _ry += (_player.y - _ry) * 0.35;
        if (Math.Abs(_rx - _player.x) < 0.03) _rx = _player.x;
        if (Math.Abs(_ry - _player.y) < 0.03) _ry = _player.y;

        if (_bumpTicks > 0) _bumpTicks--;
        if (_winFlash > 0) _winFlash--;
        for (var i = _floats.Count - 1; i >= 0; i--)
        {
            _floats[i] = (_floats[i].text, _floats[i].rx, _floats[i].ry, _floats[i].age + 1);
            if (_floats[i].age > 45) _floats.RemoveAt(i);
        }

        Render();
    }

    // ---------- 渲染 ----------
    private void Render()
    {
        var canvas = _canvas!;
        canvas.Children.Clear();
        var board = _n * _cell;
        canvas.Width = board;
        canvas.Height = board;
        if (_boardWrap != null)
        {
            _boardWrap.Width = board;
            _boardWrap.Height = board;
        }

        // 浅色通道背景
        canvas.Children.Add(new Rectangle
        {
            Width = board,
            Height = board,
            Fill = Brush.Parse("#F5F5F0")
        });

        // 提示路径
        if (_showHint && _hintPath != null)
        {
            foreach (var (x, y) in _hintPath)
            {
                canvas.Children.Add(new Rectangle
                {
                    Width = _cell,
                    Height = _cell,
                    Fill = Brush.Parse("#FFF59D"),
                    Opacity = 0.55
                }.Also(r => { Canvas.SetLeft(r, x * _cell); Canvas.SetTop(r, y * _cell); }));
            }
        }

        // 起点(绿) / 终点(红) 着色
        AddCellTint(0, 0, "#A5D6A7");
        AddCellTint(_n - 1, _n - 1, "#EF9A9A");

        // 玩家
        var pr = _cell * 0.32;
        var pcx = _rx * _cell + _cell / 2;
        var pcy = _ry * _cell + _cell / 2;
        var playerColor = _bumpTicks > 0 ? "#E53935" : "#1E88E5";
        canvas.Children.Add(new Ellipse
        {
            Width = pr * 2,
            Height = pr * 2,
            Fill = Brush.Parse(playerColor),
            Stroke = Brush.Parse("#0D47A1"),
            StrokeThickness = 1
        }.Also(e => { Canvas.SetLeft(e, pcx - pr); Canvas.SetTop(e, pcy - pr); }));

        // 终点闪光
        if (_winFlash > 0)
        {
            var t = _winFlash / 22.0;
            var gr = _cell * (0.4 + (1 - t) * 0.8);
            canvas.Children.Add(new Ellipse
            {
                Width = gr * 2,
                Height = gr * 2,
                Fill = Brush.Parse("#FFEB3B"),
                Opacity = 0.5 * t
            }.Also(e => { Canvas.SetLeft(e, (_n - 1) * _cell + _cell / 2 - gr); Canvas.SetTop(e, (_n - 1) * _cell + _cell / 2 - gr); }));
        }

        // 黑色墙体
        for (var y = 0; y < _n; y++)
        {
            for (var x = 0; x < _n; x++)
            {
                var c = _grid[y * _n + x];
                var ox = x * _cell;
                var oy = y * _cell;
                if (c.Top) AddLine(ox, oy, ox + _cell, oy);
                if (c.Bottom) AddLine(ox, oy + _cell, ox + _cell, oy + _cell);
                if (c.Left) AddLine(ox, oy, ox, oy + _cell);
                if (c.Right) AddLine(ox + _cell, oy, ox + _cell, oy + _cell);
            }
        }

        // 飘分文字
        foreach (var f in _floats)
        {
            var fa = f.age / 45.0;
            var fx = f.rx * _cell + _cell / 2 - 12;
            var fy = f.ry * _cell + _cell / 2 - 20 - fa * 26;
            var tb = new TextBlock
            {
                Text = f.text,
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse("#2E7D32"),
                Opacity = 1 - fa
            };
            Canvas.SetLeft(tb, fx);
            Canvas.SetTop(tb, fy);
            canvas.Children.Add(tb);
        }

        if (_headerText != null)
        {
            var best = _settings.GetBest("maze");
            _headerText.Text = Localization.Pick(
                $"第 {_level} 关 ({_n}×{_n})　本关 {Fmt(_levelMs)}　总 {Fmt(_totalMs)}　通关 {_clears}　分 {_score}　最高关 {best}",
                $"Level {_level} ({_n}×{_n})  Lv {Fmt(_levelMs)}  Tot {Fmt(_totalMs)}  Clears {_clears}  Score {_score}  Best {best}");
        }
    }

    private void AddCellTint(int x, int y, string color)
    {
        _canvas!.Children.Add(new Rectangle
        {
            Width = _cell,
            Height = _cell,
            Fill = Brush.Parse(color),
            Opacity = 0.85
        }.Also(r => { Canvas.SetLeft(r, x * _cell); Canvas.SetTop(r, y * _cell); }));
    }

    private void AddLine(double x1, double y1, double x2, double y2)
    {
        _canvas!.Children.Add(new Line
        {
            StartPoint = new Point(x1, y1),
            EndPoint = new Point(x2, y2),
            Stroke = Brush.Parse("#263238"),
            StrokeThickness = WallPx
        });
    }

    private static string Fmt(double ms)
    {
        var s = (int)(ms / 1000);
        return $"{s / 60}:{s % 60:00}";
    }
}

// 小工具：链式设置 Canvas 位置
internal static class _MazeExt
{
    public static T Also<T>(this T obj, Action<T> action) where T : Control
    {
        action(obj);
        return obj;
    }
}
