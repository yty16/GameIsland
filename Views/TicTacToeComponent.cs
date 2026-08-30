using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using System.Linq;
using GameIsland.Models;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0001-4AAA-8AAA-000000000001",
    "Tic-Tac-Toe 井字棋",
    description: "经典井字棋，支持双人对战与简单 AI / Classic tic-tac-toe: two-player or simple AI")]
public class TicTacToeComponent : ComponentBase
{
    private enum Cell { Empty, X, O }

    private Cell[] _board = new Cell[9];
    private bool _xTurn = true;
    private bool _gameOver;
    private bool _vsAi = true;
    private Cell _winner = Cell.Empty;

    private readonly Button[] _cells = new Button[9];
    private TextBlock? _statusText;
    private Button? _aiBtn;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        UpdateStatus();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _statusText = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#333333")
        };
        header.Children.Add(_statusText);

        _aiBtn = new Button
        {
            Content = Localization.Pick("对战 AI", "VS AI"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        _aiBtn.Click += (_, _) =>
        {
            _vsAi = !_vsAi;
            if (_aiBtn != null)
            {
                _aiBtn.Content = _vsAi ? Localization.Pick("对战 AI", "VS AI") : Localization.Pick("双人", "Two Players");
                _aiBtn.Background = Brush.Parse(_vsAi ? "#E3F2FD" : "#E0E0E0");
            }
            UpdateStatus();
        };
        header.Children.Add(_aiBtn);

        var resetBtn = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        resetBtn.Click += (_, _) => Reset();
        header.Children.Add(resetBtn);
        root.Children.Add(header);

        var grid = new Grid
        {
            Width = 156,
            Height = 156,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };
        grid.ColumnDefinitions = new ColumnDefinitions("* * *");
        grid.RowDefinitions = new RowDefinitions("* * *");

        for (var i = 0; i < 9; i++)
        {
            var b = new Button
            {
                FontSize = 30,
                FontWeight = FontWeight.Bold,
                Margin = new Thickness(2),
                Background = Brush.Parse("#F5F5F5"),
                Foreground = Brushes.Black,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Tag = i
            };
            b.Click += OnCellClick;
            Grid.SetRow(b, i / 3);
            Grid.SetColumn(b, i % 3);
            _cells[i] = b;
            grid.Children.Add(b);
        }
        root.Children.Add(grid);

        Content = root;
    }

    private void OnCellClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not int idx) return;
        if (_gameOver || _board[idx] != Cell.Empty) return;
        if (!_xTurn && _vsAi) return;

        var c = _xTurn ? Cell.X : Cell.O;
        Place(idx, c);

        if (!_gameOver && _vsAi)
        {
            var ai = ChooseAiMove();
            if (ai >= 0) Place(ai, Cell.O);
        }
    }

    private void Place(int idx, Cell c)
    {
        AudioManager.PlayMove();
        _board[idx] = c;
        _cells[idx].Content = c == Cell.X ? "X" : "O";
        _cells[idx].Foreground = c == Cell.X ? Brush.Parse("#2196F3") : Brush.Parse("#F44336");
        _xTurn = !_xTurn;
        CheckEnd();
        UpdateStatus();
    }

    private static readonly int[][] Lines =
    {
        new[] { 0, 1, 2 }, new[] { 3, 4, 5 }, new[] { 6, 7, 8 },
        new[] { 0, 3, 6 }, new[] { 1, 4, 7 }, new[] { 2, 5, 8 },
        new[] { 0, 4, 8 }, new[] { 2, 4, 6 }
    };

    private void CheckEnd()
    {
        foreach (var l in Lines)
        {
            if (_board[l[0]] != Cell.Empty && _board[l[0]] == _board[l[1]] && _board[l[1]] == _board[l[2]])
            {
            _gameOver = true;
            _winner = _board[l[0]];
            if (_winner == Cell.X) AudioManager.PlayWin();
            else AudioManager.PlayGameOver();
            return;
            }
        }
        if (_board.All(c => c != Cell.Empty))
        {
            _gameOver = true;
            _winner = Cell.Empty;
        }
    }

    private int ChooseAiMove()
    {
        for (var i = 0; i < 9; i++)
            if (_board[i] == Cell.Empty && WouldWin(i, Cell.O)) return i;
        for (var i = 0; i < 9; i++)
            if (_board[i] == Cell.Empty && WouldWin(i, Cell.X)) return i;
        if (_board[4] == Cell.Empty) return 4;

        var rnd = new Random();
        var empties = Enumerable.Range(0, 9).Where(i => _board[i] == Cell.Empty).ToList();
        return empties.Count == 0 ? -1 : empties[rnd.Next(empties.Count)];
    }

    private bool WouldWin(int idx, Cell c)
    {
        _board[idx] = c;
        var win = false;
        foreach (var l in Lines)
            if (_board[l[0]] == c && _board[l[1]] == c && _board[l[2]] == c) win = true;
        _board[idx] = Cell.Empty;
        return win;
    }

    private void UpdateStatus()
    {
        if (_statusText == null) return;
        if (_gameOver)
            _statusText.Text = _winner == Cell.Empty ? Localization.Pick("平局！", "Draw!") : (_winner == Cell.X ? Localization.Pick("X 获胜！", "X wins!") : Localization.Pick("O 获胜！", "O wins!"));
        else
            _statusText.Text = _xTurn ? Localization.Pick("轮到 X", "X's turn") : (_vsAi ? Localization.Pick("AI 思考中…", "AI is thinking…") : Localization.Pick("轮到 O", "O's turn"));
    }

    private void Reset()
    {
        _board = new Cell[9];
        _xTurn = true;
        _gameOver = false;
        _winner = Cell.Empty;
        foreach (var b in _cells)
        {
            b.Content = "";
            b.Foreground = Brushes.Black;
        }
        UpdateStatus();
    }
}
