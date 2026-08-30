using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using GameIsland.Helpers;
using GameIsland.Audio;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0020-4AAA-8AAA-000000000020",
    "Reversi 黑白棋",
    description: "8×8 翻转吃子，带可切换难度 AI + 落子/翻转动画与音效 / 8×8 reversi with difficulty-selectable AI")]
public class ReversiComponent : ComponentBase
{
    private const int Size = 8;
    private const int CellPx = 40;
    // 0=空, 1=黑(玩家), 2=白(AI)
    private readonly int[,] _board = new int[Size, Size];
    private readonly Border?[] _cells = new Border?[Size * Size];
    private readonly Ellipse?[] _disks = new Ellipse?[Size * Size];
    private readonly Ellipse?[] _hints = new Ellipse?[Size * Size];

    private readonly Ellipse _cursor = new()
    {
        Width = CellPx - 8,
        Height = CellPx - 8,
        Fill = Brushes.Transparent,
        Stroke = Brush.Parse("#FFB300"),
        StrokeThickness = 3,
        StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 3, 2 },
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        IsVisible = false
    };

    private readonly GameSettings _settings = GameSettings.Load();
    private readonly DispatcherTimer _aiTimer = new();
    private readonly DispatcherTimer _animTimer = new();
    private readonly Random _rnd = new();

    private int _turn = 1;            // 1=黑(玩家) 2=白(AI)
    private int _difficulty;          // 0=简单 1=普通 2=困难
    private bool _started;
    private bool _gameOver;
    private bool _busy;
    private int _wins;
    private int _cx = Size / 2 - 1;
    private int _cy = Size / 2 - 1;

    private TextBlock? _headerText;
    private TextBlock? _statusText;
    private Button? _diffBtn;
    private Border? _overlay;
    private StackPanel? _overlayContent;
    private readonly List<Anim> _anims = new();
    private Action? _afterAnim;

    // 位置权重（角最高，角旁最低），困难 AI 评估用
    private static readonly int[,] W =
    {
        { 120, -20,  20,   5,   5,  20, -20, 120 },
        { -20, -40,  -5,  -5,  -5,  -5, -40, -20 },
        {  20,  -5,  15,   3,   3,  15,  -5,  20 },
        {   5,  -5,   3,   3,   3,   3,  -5,   5 },
        {   5,  -5,   3,   3,   3,   3,  -5,   5 },
        {  20,  -5,  15,   3,   3,  15,  -5,  20 },
        { -20, -40,  -5,  -5,  -5,  -5, -40, -20 },
        { 120, -20,  20,   5,   5,  20, -20, 120 }
    };

    private static readonly (int dx, int dy)[] Dirs =
    {
        (-1, -1), (0, -1), (1, -1),
        (-1,  0),          (1,  0),
        (-1,  1), (0,  1), (1,  1)
    };

    private class Anim
    {
        public int Idx;
        public char Kind;   // 'a' 落子出现, 'f' 翻转动画
        public int Color;   // 目标颜色
        public int Age;
        public int Dur;
    }

    public ReversiComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        _aiTimer.Interval = TimeSpan.FromMilliseconds(450);
        _aiTimer.Tick += (_, _) => AiThink();
        _animTimer.Interval = TimeSpan.FromMilliseconds(33);
        _animTimer.Tick += AnimTick;
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        this.Unloaded += OnUnloaded;
        NewGame(true);   // 初始棋盘 + 开始遮罩
    }

    private void OnUnloaded(object? sender, System.EventArgs e)
    {
        _aiTimer.Stop();
        _animTimer.Stop();
        this.Unloaded -= OnUnloaded;
    }

    // ---------- 构建 UI ----------
    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _headerText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_headerText);

        _diffBtn = new Button
        {
            Content = Localization.Pick("难度：普通", "Difficulty: Normal"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#FFF3E0"),
            CornerRadius = new CornerRadius(4)
        };
        _diffBtn.Click += (_, _) =>
        {
            _difficulty = (_difficulty + 1) % 3;
            UpdateDiffLabel();
        };
        header.Children.Add(_diffBtn);

        var restart = new Button
        {
            Content = Localization.Pick("重新开局", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => NewGame(false);
        header.Children.Add(restart);
        root.Children.Add(header);

        var board = new Grid
        {
            Width = Size * CellPx,
            Height = Size * CellPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#B98A5E"),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", Size))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", Size)))
        };

        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var idx = y * Size + x;
                var cell = new Border
                {
                    Margin = new Thickness(1),
                    Background = Brush.Parse((x + y) % 2 == 0 ? "#E8C9A0" : "#D9B487"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                var disk = new Ellipse
                {
                    Width = CellPx - 8,
                    Height = CellPx - 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsVisible = false,
                    RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
                };
                cell.Child = disk;
                cell.Tag = idx;
                cell.PointerPressed += CellPressed;
                _cells[idx] = cell;
                _disks[idx] = disk;
                Grid.SetRow(cell, y);
                Grid.SetColumn(cell, x);
                board.Children.Add(cell);

                // 合法落子提示点
                var hint = new Ellipse
                {
                    Width = 10,
                    Height = 10,
                    Fill = Brush.Parse("#2E7D32"),
                    Opacity = 0.55,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsVisible = false
                };
                _hints[idx] = hint;
                Grid.SetRow(hint, y);
                Grid.SetColumn(hint, x);
                board.Children.Add(hint);
            }
        }

        Grid.SetRow(_cursor, _cy);
        Grid.SetColumn(_cursor, _cx);
        board.Children.Add(_cursor);

        // 触摸：滑动移动光标，点击格子落子
        SwipeInput.Attach(board,
            dir =>
            {
                if (!_started || _busy || _gameOver || _turn != 1) return;
                switch (dir)
                {
                    case SwipeDir.Up: _cy = Math.Max(0, _cy - 1); break;
                    case SwipeDir.Down: _cy = Math.Min(Size - 1, _cy + 1); break;
                    case SwipeDir.Left: _cx = Math.Max(0, _cx - 1); break;
                    case SwipeDir.Right: _cx = Math.Min(Size - 1, _cx + 1); break;
                }
                Render();
            },
            pt =>
            {
                if (!_started || _busy || _gameOver || _turn != 1) return;
                var c = (int)(pt.X / CellPx);
                var r = (int)(pt.Y / CellPx);
                if (r >= 0 && r < Size && c >= 0 && c < Size)
                {
                    _cx = c;
                    _cy = r;
                    PlayerMove(c, r);
                }
            });

        var boardWrap = new Grid();
        boardWrap.Children.Add(board);
        _overlay = new Border
        {
            Background = Brush.Parse("#000000"),
            Opacity = 0.6,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _overlayContent = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _overlay.Child = _overlayContent;
        boardWrap.Children.Add(_overlay);
        root.Children.Add(boardWrap);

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

    private void CellPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border b || b.Tag is not int idx) return;
        if (!_started || _busy || _gameOver || _turn != 1) return;
        var x = idx % Size;
        var y = idx / Size;
        _cx = x;
        _cy = y;
        PlayerMove(x, y);
    }

    private void UpdateDiffLabel()
    {
        if (_diffBtn != null)
            _diffBtn.Content = Localization.Pick(
                _difficulty == 0 ? "难度：简单" : _difficulty == 1 ? "难度：普通" : "难度：困难",
                _difficulty == 0 ? "Difficulty: Easy" : _difficulty == 1 ? "Difficulty: Normal" : "Difficulty: Hard");
    }

    // ---------- 游戏流程 ----------
    private void NewGame(bool showStart)
    {
        _aiTimer.Stop();
        _animTimer.Stop();
        _anims.Clear();
        _busy = false;
        _gameOver = false;
        _turn = 1;
        _wins = _settings.GetBest("reversi_win");
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                _board[y, x] = 0;

        var m = Size / 2;
        _board[m - 1, m - 1] = 2; // 白
        _board[m, m] = 2;         // 白
        _board[m - 1, m] = 1;     // 黑
        _board[m, m - 1] = 1;     // 黑

        _cx = m - 1;
        _cy = m - 1;
        SyncDisks();
        UpdateDiffLabel();
        _started = !showStart;
        if (showStart) ShowStartOverlay();
        else if (_overlay != null) _overlay.IsVisible = false;
        Render();
    }

    private void ShowStartOverlay()
    {
        if (_overlay == null || _overlayContent == null) return;
        _overlayContent.Children.Clear();
        _overlayContent.Children.Add(new TextBlock
        {
            Text = Localization.Pick("黑白棋 Reversi", "Reversi"),
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FFFFFF"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _overlayContent.Children.Add(new TextBlock
        {
            Text = Localization.Pick("你执黑先手，夹住白棋即可翻转。", "You play Black first; flank White to flip."),
            FontSize = 12,
            Foreground = Brush.Parse("#EEEEEE"),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var btn = new Button
        {
            Content = Localization.Pick("开始游戏", "Start Game"),
            FontSize = 14,
            Padding = new Thickness(18, 6),
            Background = Brush.Parse("#4CAF50"),
            Foreground = Brush.Parse("#FFFFFF"),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        btn.Click += (_, _) => NewGame(false);
        _overlayContent.Children.Add(btn);
        _overlay.IsVisible = true;
    }

    private void ShowResultOverlay(string title, string sub)
    {
        if (_overlay == null || _overlayContent == null) return;
        _overlayContent.Children.Clear();
        _overlayContent.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FFFFFF"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _overlayContent.Children.Add(new TextBlock
        {
            Text = sub,
            FontSize = 13,
            Foreground = Brush.Parse("#EEEEEE"),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var btn = new Button
        {
            Content = Localization.Pick("再来一局", "Play Again"),
            FontSize = 14,
            Padding = new Thickness(18, 6),
            Background = Brush.Parse("#4CAF50"),
            Foreground = Brush.Parse("#FFFFFF"),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        btn.Click += (_, _) => NewGame(false);
        _overlayContent.Children.Add(btn);
        _overlay.IsVisible = true;
    }

    // ---------- 规则逻辑（可作用于任意棋盘，便于 AI 搜索） ----------
    private static bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size;

    private static int CountLineOn(int[,] b, int x, int y, int color, (int dx, int dy) d)
    {
        var opp = color == 1 ? 2 : 1;
        var cx = x + d.dx;
        var cy = y + d.dy;
        var count = 0;
        while (InBounds(cx, cy) && b[cy, cx] == opp)
        {
            count++;
            cx += d.dx;
            cy += d.dy;
        }
        if (count > 0 && InBounds(cx, cy) && b[cy, cx] == color)
            return count;
        return 0;
    }

    private static int FlipCountOn(int[,] b, int x, int y, int color)
    {
        if (b[y, x] != 0) return 0;
        var total = 0;
        foreach (var d in Dirs)
            total += CountLineOn(b, x, y, color, d);
        return total;
    }

    private static List<(int x, int y)> LegalMovesOn(int[,] b, int color)
    {
        var res = new List<(int x, int y)>();
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                if (b[y, x] == 0 && FlipCountOn(b, x, y, color) > 0)
                    res.Add((x, y));
        return res;
    }

    private static void ApplyOn(int[,] b, int x, int y, int color)
    {
        b[y, x] = color;
        foreach (var d in Dirs)
        {
            var n = CountLineOn(b, x, y, color, d);
            for (var i = 1; i <= n; i++)
                b[y + d.dy * i, x + d.dx * i] = color;
        }
    }

    private static int[,] Clone(int[,] src)
    {
        var d = new int[Size, Size];
        Buffer.BlockCopy(src, 0, d, 0, Size * Size * 4);
        return d;
    }

    private static int Other(int c) => c == 1 ? 2 : 1;

    private int CountDisks(int color)
    {
        var c = 0;
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
                if (_board[y, x] == color) c++;
        return c;
    }

    private static int EvalBoard(int[,] b, int ai)
    {
        var opp = Other(ai);
        var pd = 0; var od = 0; var pc = 0; var oc = 0; var empty = 0;
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var v = b[y, x];
                if (v == ai) { pd += W[y, x]; pc++; }
                else if (v == opp) { od += W[y, x]; oc++; }
                else empty++;
            }
        var pm = LegalMovesOn(b, ai).Count;
        var om = LegalMovesOn(b, opp).Count;
        if (empty <= 8) return (pc - oc) * 100 + (pd - od);  // 残局重盘面差
        return (pd - od) + (pm - om) * 10 + (pc - oc) * 2;
    }

    // 困难 AI：带 alpha-beta 剪枝的极小化极大搜索
    private static (int score, (int x, int y)? move) Search(int[,] b, int color, int depth, int alpha, int beta, int ai)
    {
        var moves = LegalMovesOn(b, color);
        if (depth == 0 || moves.Count == 0)
            return (EvalBoard(b, ai), null);
        moves.Sort((m1, m2) => FlipCountOn(b, m2.x, m2.y, color) - FlipCountOn(b, m1.x, m1.y, color));
        (int x, int y)? bestMove = null;
        if (color == ai)
        {
            var best = int.MinValue;
            foreach (var m in moves)
            {
                var nb = Clone(b);
                ApplyOn(nb, m.x, m.y, color);
                var (sc, _) = Search(nb, Other(color), depth - 1, alpha, beta, ai);
                if (sc > best) { best = sc; bestMove = m; }
                alpha = Math.Max(alpha, best);
                if (alpha >= beta) break;
            }
            return (best, bestMove);
        }
        else
        {
            var best = int.MaxValue;
            foreach (var m in moves)
            {
                var nb = Clone(b);
                ApplyOn(nb, m.x, m.y, color);
                var (sc, _) = Search(nb, Other(color), depth - 1, alpha, beta, ai);
                if (sc < best) { best = sc; bestMove = m; }
                beta = Math.Min(beta, best);
                if (alpha >= beta) break;
            }
            return (best, bestMove);
        }
    }

    private (int x, int y)? ChooseAiMove()
    {
        var moves = LegalMovesOn(_board, 2);
        if (moves.Count == 0) return null;
        if (_difficulty == 0)
            return moves[_rnd.Next(moves.Count)];
        if (_difficulty == 1)
        {
            var best = -1;
            var bm = new List<(int x, int y)>();
            foreach (var m in moves)
            {
                var c = FlipCountOn(_board, m.x, m.y, 2);
                if (c > best) { best = c; bm.Clear(); bm.Add(m); }
                else if (c == best) bm.Add(m);
            }
            return bm[_rnd.Next(bm.Count)];
        }
        var (_, mv) = Search(Clone(_board), 2, 4, int.MinValue, int.MaxValue, 2);
        return mv ?? moves[_rnd.Next(moves.Count)];
    }

    // ---------- 落子与动画 ----------
    private void PlayerMove(int x, int y)
    {
        if (!_started || _busy || _gameOver || _turn != 1) return;
        if (_board[y, x] != 0 || FlipCountOn(_board, x, y, 1) == 0) return;
        DoMove(x, y, 1, () => AdvanceTurn(1));
    }

    private void DoMove(int x, int y, int color, Action after)
    {
        // 收集翻转格
        var flipped = new List<(int x, int y)>();
        foreach (var d in Dirs)
        {
            var n = CountLineOn(_board, x, y, color, d);
            for (var i = 1; i <= n; i++)
                flipped.Add((x + d.dx * i, y + d.dy * i));
        }
        // 逻辑落子
        _board[y, x] = color;
        foreach (var f in flipped)
            _board[f.y, f.x] = color;

        // 动画
        var anims = new List<Anim>();
        var placed = y * Size + x;
        var pd = _disks[placed]!;
        pd.IsVisible = true;
        pd.Fill = DiskBrush(color);
        pd.RenderTransform = new ScaleTransform(0, 0);
        anims.Add(new Anim { Idx = placed, Kind = 'a', Color = color, Age = 0, Dur = 150 });
        AudioManager.PlayReversiPlace();

        foreach (var f in flipped)
        {
            var fi = f.y * Size + f.x;
            var fd = _disks[fi]!;
            fd.Fill = DiskBrush(Other(color));
            fd.RenderTransform = new RotateTransform(0);
            anims.Add(new Anim { Idx = fi, Kind = 'f', Color = color, Age = 0, Dur = 240 });
        }
        if (flipped.Count > 0) AudioManager.PlayReversiFlip();

        _anims.Clear();
        _anims.AddRange(anims);
        _afterAnim = after;
        _busy = true;
        if (!_animTimer.IsEnabled) _animTimer.Start();
        Render();
    }

    private void AnimTick(object? sender, EventArgs e)
    {
        for (var i = _anims.Count - 1; i >= 0; i--)
        {
            var a = _anims[i];
            a.Age += 33;
            var p = (double)a.Age / a.Dur;
            var d = _disks[a.Idx]!;
            if (p >= 1)
            {
                if (a.Kind == 'f') d.Fill = DiskBrush(a.Color);
                d.RenderTransform = null;
                _anims.RemoveAt(i);
            }
            else if (a.Kind == 'a')
            {
                var s = 0.2 + 0.8 * p;
                d.RenderTransform = new ScaleTransform(s, s);
            }
            else
            {
                d.RenderTransform = new RotateTransform(180 * p);
                if (p >= 0.5) d.Fill = DiskBrush(a.Color);
            }
        }
        if (_anims.Count == 0)
        {
            _animTimer.Stop();
            _busy = false;
            var act = _afterAnim;
            _afterAnim = null;
            SyncDisks();
            Render();
            act?.Invoke();
        }
    }

    private void AiThink()
    {
        _aiTimer.Stop();
        if (!_started || _gameOver || _turn != 2) return;
        var move = ChooseAiMove();
        if (move == null) { AdvanceTurn(2); return; }
        DoMove(move.Value.x, move.Value.y, 2, () => AdvanceTurn(2));
    }

    // ---------- 回合流转 ----------
    private void AdvanceTurn(int justMoved)
    {
        var next = justMoved == 1 ? 2 : 1;
        if (LegalMovesOn(_board, next).Count > 0)
        {
            _turn = next;
            if (next == 2)
            {
                SetStatus(Localization.Pick("AI 思考中…", "AI is thinking…"));
                _aiTimer.Start();
            }
            else
            {
                SetStatus(Localization.Pick("轮到你（黑）。", "Your turn (Black)."));
            }
        }
        else if (LegalMovesOn(_board, justMoved).Count > 0)
        {
            _turn = justMoved;
            SetStatus(justMoved == 1
                ? Localization.Pick("AI 无路可走，你继续。", "AI has no move; you continue.")
                : Localization.Pick("你无路可走，AI 继续。", "You have no move; AI continues."));
            if (justMoved == 2) _aiTimer.Start();   // AI 继续
        }
        else
        {
            EndGame();
        }
    }

    private void EndGame()
    {
        _gameOver = true;
        var b = CountDisks(1);
        var w = CountDisks(2);
        AudioManager.PlayReversiEnd();
        if (b > w)
        {
            _wins++;
            _settings.UpdateBest("reversi_win", _wins);
            _settings.Save();
            SetStatus(Localization.Pick($"你赢了！黑 {b} : 白 {w}", $"You win! Black {b} : White {w}"));
            ShowResultOverlay(Localization.Pick("🎉 你赢了！", "🎉 You Win!"),
                Localization.Pick($"黑 {b} : 白 {w}　累计胜场 {_wins}", $"Black {b} : White {w}　Wins {_wins}"));
        }
        else if (w > b)
        {
            SetStatus(Localization.Pick($"AI 获胜。黑 {b} : 白 {w}", $"AI wins. Black {b} : White {w}"));
            ShowResultOverlay(Localization.Pick("AI 获胜", "AI Wins"),
                Localization.Pick($"黑 {b} : 白 {w}　累计胜场 {_wins}", $"Black {b} : White {w}　Wins {_wins}"));
        }
        else
        {
            SetStatus(Localization.Pick($"平局。黑 {b} : 白 {w}", $"Draw. Black {b} : White {w}"));
            ShowResultOverlay(Localization.Pick("平局", "Draw"),
                Localization.Pick($"黑 {b} : 白 {w}", $"Black {b} : White {w}"));
        }
        Render();
    }

    private void SetStatus(string s)
    {
        if (_statusText != null) _statusText.Text = s;
    }

    // ---------- 渲染 ----------
    private static IBrush DiskBrush(int c) => c == 1 ? Brush.Parse("#1A1A1A") : Brush.Parse("#F8F8F8");

    private void SyncDisks()
    {
        for (var i = 0; i < _disks.Length; i++)
        {
            var v = _board[i / Size, i % Size];
            var disk = _disks[i]!;
            disk.IsVisible = v != 0;
            disk.Fill = v == 0 ? Brushes.Transparent : DiskBrush(v);
            disk.RenderTransform = null;
        }
    }

    private void Render()
    {
        var b = CountDisks(1);
        var w = CountDisks(2);
        if (_headerText != null)
            _headerText.Text = Localization.Pick(
                $"黑(你) {b}  ·  白(AI) {w}  ·  胜场 {_wins}",
                $"Black (You) {b}  ·  White (AI) {w}  ·  Wins {_wins}");

        if (!_gameOver && _started)
        {
            if (_turn == 1) SetStatus(Localization.Pick("轮到你（黑）。方向键移动，回车落子。", "Your turn (Black). Arrow keys move, Enter places."));
            else SetStatus(Localization.Pick("AI 思考中…", "AI is thinking…"));
        }

        var showCursor = _started && !_busy && !_gameOver && _turn == 1;
        _cursor.IsVisible = showCursor;
        Grid.SetRow(_cursor, _cy);
        Grid.SetColumn(_cursor, _cx);

        var hints = _started && !_busy && !_gameOver && _turn == 1 ? LegalMovesOn(_board, 1) : new List<(int x, int y)>();
        for (var i = 0; i < _hints.Length; i++)
        {
            var hx = i % Size;
            var hy = i / Size;
            _hints[i]!.IsVisible = hints.Any(m => m.x == hx && m.y == hy);
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (!_started || _busy || _gameOver || _turn != 1) return;
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _cx = Math.Max(0, _cx - 1); break;
            case Key.Right: _cx = Math.Min(Size - 1, _cx + 1); break;
            case Key.Up: _cy = Math.Max(0, _cy - 1); break;
            case Key.Down: _cy = Math.Min(Size - 1, _cy + 1); break;
            case Key.Enter:
            case Key.Space:
                PlayerMove(_cx, _cy);
                return;
            default:
                return;
        }
        Render();
    }
}
