using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System.Collections.Generic;
using System.Linq;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0021-4AAA-8AAA-000000000021",
    "Checkers 西洋跳棋",
    description: "斜走跳吃，带 AI 对手 / Diagonal moves and jumps, with an AI opponent")]
public class CheckersComponent : ComponentBase
{
    private const int N = 8;          // 8x8 棋盘
    private const int CellPx = 36;    // 每格像素

    private enum Side { Red, Black }  // Red=玩家(下), Black=AI(上)

    private sealed class Piece
    {
        public Side Color;
        public bool King;
    }

    private sealed class Move
    {
        public int Fx, Fy, Tx, Ty;
        public bool IsCapture;
        public Move(int fx, int fy, int tx, int ty, bool cap)
        {
            Fx = fx; Fy = fy; Tx = tx; Ty = ty; IsCapture = cap;
        }
    }

    private readonly Piece?[,] _board = new Piece?[N, N];
    private readonly Border?[] _cells = new Border?[N * N];
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly System.Random _rnd = new();

    private (int x, int y)? _selected;
    private readonly List<(int x, int y)> _legalTargets = new();
    private readonly List<Move> _legalMoves = new();
    private bool _mustContinue;        // 多连跳续走
    private Side _turn = Side.Red;
    private bool _gameOver;
    private int _wins;

    private readonly DispatcherTimer _aiTimer = new();
    private TextBlock? _statusText;
    private TextBlock? _winText;

    public CheckersComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _aiTimer.Interval = System.TimeSpan.FromMilliseconds(450);
        _aiTimer.Tick += (_, _) => AiStep();
        this.Unloaded += (_, _) => _aiTimer.Stop();
        StartGame();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.R) StartGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _winText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_winText);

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

        var board = new Grid
        {
            Width = N * CellPx,
            Height = N * CellPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", N))),
            ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", N)))
        };

        for (var y = 0; y < N; y++)
        {
            for (var x = 0; x < N; x++)
            {
                var idx = y * N + x;
                var cell = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                var lx = x; var ly = y;
                cell.PointerPressed += (_, _) => OnCellClick(lx, ly);
                _cells[idx] = cell;
                Grid.SetRow(cell, y);
                Grid.SetColumn(cell, x);
                board.Children.Add(cell);
            }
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

    private void StartGame()
    {
        _aiTimer.Stop();
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
                _board[y, x] = null;

        // AI(黑) 占据顶部三行，玩家(红) 占据底部三行（仅深色格）
        for (var y = 0; y < N; y++)
        {
            for (var x = 0; x < N; x++)
            {
                if (!IsDark(x, y)) continue;
                if (y < 3) _board[y, x] = new Piece { Color = Side.Black };
                else if (y > N - 4) _board[y, x] = new Piece { Color = Side.Red };
            }
        }

        _selected = null;
        _legalTargets.Clear();
        _legalMoves.Clear();
        _mustContinue = false;
        _turn = Side.Red;
        _gameOver = false;
        _wins = _settings.GetBest("checkers_win");

        if (_statusText != null) _statusText.Text = Localization.Pick("你的回合（红）：点击棋子选择，再点目标格移动。", "Your turn (Red): tap a piece to select it, then tap a target square to move.");
        Render();
    }

    // ---------- 规则 ----------
    private static bool IsDark(int x, int y) => (x + y) % 2 == 1;
    private static bool InBounds(int x, int y) => x >= 0 && x < N && y >= 0 && y < N;

    private static List<(int dx, int dy)> DirsFor(Piece p)
    {
        if (p.King) return new() { (-1, -1), (1, -1), (-1, 1), (1, 1) };
        return p.Color == Side.Red
            ? new() { (-1, -1), (1, -1) }   // 向上
            : new() { (-1, 1), (1, 1) };    // 向下
    }

    private List<Move> GetMovesFor(int x, int y)
    {
        var p = _board[y, x];
        var res = new List<Move>();
        if (p == null) return res;

        foreach (var (dx, dy) in DirsFor(p))
        {
            // 普通走子
            var nx = x + dx;
            var ny = y + dy;
            if (InBounds(nx, ny) && IsDark(nx, ny) && _board[ny, nx] == null)
                res.Add(new Move(x, y, nx, ny, false));

            // 跳吃
            var mx = x + dx;
            var my = y + dy;
            var lx = x + 2 * dx;
            var ly = y + 2 * dy;
            if (!InBounds(lx, ly) || !IsDark(lx, ly) || _board[ly, lx] != null) continue;
            var mid = _board[my, mx];
            if (mid != null && mid.Color != p.Color)
                res.Add(new Move(x, y, lx, ly, true));
        }
        return res;
    }

    private List<Move> GetAllMoves(Side color)
    {
        var res = new List<Move>();
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var p = _board[y, x];
                if (p != null && p.Color == color)
                    res.AddRange(GetMovesFor(x, y));
            }
        return res;
    }

    private bool HasMoves(Side color)
    {
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var p = _board[y, x];
                if (p != null && p.Color == color && GetMovesFor(x, y).Count > 0)
                    return true;
            }
        return false;
    }

    private bool HasPieces(Side color)
    {
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var p = _board[y, x];
                if (p != null && p.Color == color) return true;
            }
        return false;
    }

    // 执行一步，返回是否发生升王
    private bool ApplyMove(int fx, int fy, int tx, int ty, bool isCapture)
    {
        if (isCapture) AudioManager.PlayHit();
        else AudioManager.PlayMove();
        var p = _board[fy, fx]!;
        _board[fy, fx] = null;
        if (isCapture)
        {
            var cx = (fx + tx) / 2;
            var cy = (fy + ty) / 2;
            _board[cy, cx] = null;
        }
        bool promoted = false;
        if (!p.King)
        {
            if (p.Color == Side.Red && ty == 0) { p.King = true; promoted = true; }
            else if (p.Color == Side.Black && ty == N - 1) { p.King = true; promoted = true; }
        }
        _board[ty, tx] = p;
        return promoted;
    }

    // ---------- 玩家交互 ----------
    private void OnCellClick(int x, int y)
    {
        if (_gameOver || _turn != Side.Red) return;

        if (_mustContinue)
        {
            if (_selected.HasValue && x == _selected.Value.x && y == _selected.Value.y) return;
            if (IsLegalTarget(x, y)) DoPlayerMove(x, y);
            return;
        }

        var piece = _board[y, x];
        if (piece != null && piece.Color == Side.Red)
        {
            _selected = (x, y);
            _legalMoves.Clear();
            _legalMoves.AddRange(GetMovesFor(x, y));
            _legalTargets.Clear();
            foreach (var m in _legalMoves) _legalTargets.Add((m.Tx, m.Ty));
            Render();
            return;
        }

        if (_selected.HasValue && IsLegalTarget(x, y))
        {
            DoPlayerMove(x, y);
            return;
        }

        _selected = null;
        _legalTargets.Clear();
        Render();
    }

    private bool IsLegalTarget(int x, int y)
    {
        foreach (var t in _legalTargets)
            if (t.x == x && t.y == y) return true;
        return false;
    }

    private void DoPlayerMove(int tx, int ty)
    {
        var (fx, fy) = _selected!.Value;
        Move? move = null;
        foreach (var m in _legalMoves)
            if (m.Tx == tx && m.Ty == ty) { move = m; break; }
        if (move == null) return;

        bool promoted = ApplyMove(fx, fy, tx, ty, move.IsCapture);

        if (move.IsCapture && !promoted)
        {
            var further = GetMovesFor(tx, ty).FindAll(m => m.IsCapture);
            if (further.Count > 0)
            {
                _selected = (tx, ty);
                _legalMoves.Clear();
                _legalMoves.AddRange(further);
                _legalTargets.Clear();
                foreach (var m in further) _legalTargets.Add((m.Tx, m.Ty));
                _mustContinue = true;
                Render();
                if (_statusText != null) _statusText.Text = Localization.Pick("可继续连跳！点击高亮格。", "Keep jumping! Tap a highlighted square.");
                return;
            }
        }

        _selected = null;
        _legalTargets.Clear();
        _legalMoves.Clear();
        _mustContinue = false;
        Render();

        _turn = Side.Black;
        if (CheckGameEnd()) return;
        if (_statusText != null) _statusText.Text = Localization.Pick("AI 思考中…", "AI is thinking…");
        _aiTimer.Start();
    }

    // ---------- AI ----------
    private void AiStep()
    {
        _aiTimer.Stop();
        if (_gameOver) return;

        while (true)
        {
            var moves = GetAllMoves(Side.Black);
            if (moves.Count == 0) break;
            var captures = moves.FindAll(m => m.IsCapture);
            Move mv = captures.Count > 0
                ? captures[_rnd.Next(captures.Count)]
                : moves[_rnd.Next(moves.Count)];
            bool promoted = ApplyMove(mv.Fx, mv.Fy, mv.Tx, mv.Ty, mv.IsCapture);
            if (mv.IsCapture && !promoted)
            {
                var further = GetMovesFor(mv.Tx, mv.Ty).FindAll(m => m.IsCapture);
                if (further.Count > 0) continue;
            }
            break;
        }

        Render();
        _turn = Side.Red;
        if (CheckGameEnd()) return;
        if (_statusText != null) _statusText.Text = Localization.Pick("你的回合（红）：点击棋子选择，再点目标格移动。", "Your turn (Red): tap a piece to select it, then tap a target square to move.");
    }

    private bool CheckGameEnd()
    {
        bool alive = HasPieces(_turn) && HasMoves(_turn);
        if (alive) return false;

        _gameOver = true;
        _aiTimer.Stop();
        if (_turn == Side.Red) AudioManager.PlayGameOver();
        else AudioManager.PlayWin();
        string msg;
        if (_turn == Side.Red)
        {
            msg = Localization.Pick("你输了！AI（黑）获胜。", "You lost! The AI (Black) wins.");
        }
        else
        {
            _wins++;
            _settings.UpdateBest("checkers_win", _wins);
            _settings.Save();
            msg = Localization.Pick("你赢了！🎉", "You win! 🎉");
        }
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"{msg}  累计胜场：{_settings.GetBest("checkers_win")}（点击「重开」再来）", $"{msg}  Total wins: {_settings.GetBest("checkers_win")} (click 'Restart' to play again)");
        return true;
    }

    // ---------- 渲染 ----------
    private void Render()
    {
        for (var y = 0; y < N; y++)
        {
            for (var x = 0; x < N; x++)
            {
                var cell = _cells[y * N + x]!;
                string bg = IsDark(x, y) ? "#6D4C41" : "#FFE0B2";
                if (_selected.HasValue && _selected.Value.x == x && _selected.Value.y == y)
                    bg = "#FFD54F";
                else if (IsLegalTarget(x, y))
                    bg = "#81C784";
                cell.Background = Brush.Parse(bg);

                var p = _board[y, x];
                cell.Child = p != null ? MakePiece(p) : null;
            }
        }

        if (_winText != null)
            _winText.Text = Localization.Pick($"西洋跳棋 · 累计胜场 {_settings.GetBest("checkers_win")}", $"Checkers · Total wins {_settings.GetBest("checkers_win")}");
    }

    private static Ellipse MakePiece(Piece p)
    {
        var e = new Ellipse
        {
            Width = CellPx - 8,
            Height = CellPx - 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        e.Fill = p.Color == Side.Red ? Brush.Parse("#EF5350") : Brush.Parse("#263238");
        if (p.King)
        {
            e.Stroke = Brush.Parse("#FFD54F");
            e.StrokeThickness = 3;
        }
        return e;
    }
}
