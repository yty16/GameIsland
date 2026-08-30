using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0025-4AAA-8AAA-000000000025", "Zuma 祖玛", description: "轨道上同色珠三连消除 / Match 3 balls of the same color on the track to clear them")]
public class ZumaComponent : ComponentBase
{
    private const int CW = 380, CH = 420;
    private const double TRACK_Y = 140, HOLE_X = 350;
    private const double R = 12, SPACING = 26;
    private const double SH_X = 190, SH_Y = 340;
    private const double CHAIN_SPEED = 0.45, PROJ_SPEED = 9;

    private static readonly string[] Palette =
    {
        "#E53935", "#1E88E5", "#43A047", "#FB8C00", "#8E24AA"
    };
    private static readonly IBrush[] PaletteBrushes = Palette.Select(Brush.Parse).ToArray();

    private readonly List<int> _chain = new();
    private double _chainX;
    private int _score;
    private bool _over, _won;
    private int _currentColor, _nextColor;
    private double _pX, _pY, _pVX, _pVY;
    private bool _pActive;
    private int _pColor;
    private double _mouseX = SH_X, _mouseY = TRACK_Y;
    private int _best;

    private readonly System.Random _rnd = new();
    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();

    private Canvas? _canvas;
    private TextBlock? _scoreText, _statusText;

    public ZumaComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (_, _) => _timer.Stop();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(40);
        _timer.Tick += (_, _) => Tick();
        StartGame();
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

        _canvas = new Canvas
        {
            Width = CW,
            Height = CH,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#0D1B2A"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        _canvas.PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(_canvas);
            _mouseX = p.X;
            _mouseY = p.Y;
        };
        _canvas.PointerPressed += (_, e) =>
        {
            var p = e.GetPosition(_canvas);
            _mouseX = p.X;
            _mouseY = p.Y;
            Fire();
        };
        root.Children.Add(_canvas);

        _statusText = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#888888"),
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private void StartGame()
    {
        _chain.Clear();
        const int n = 18;
        for (var i = 0; i < n; i++)
            _chain.Add(_rnd.Next(Palette.Length));
        _chainX = 90;
        _score = 0;
        _over = false;
        _won = false;
        _pActive = false;
        _currentColor = _rnd.Next(Palette.Length);
        _nextColor = _rnd.Next(Palette.Length);
        _best = _settings.GetBest("zuma");
        if (_statusText != null)
            _statusText.Text = Localization.Pick("鼠标移动瞄准，点击或空格发射；三颗同色相连即消除。", "Move the mouse to aim, click or press space to shoot; three same-color balls in a row clear.");
        _timer.Start();
        Render();
    }

    private void Fire()
    {
        if (_over || _won || _pActive) return;
        var dx = _mouseX - SH_X;
        var dy = _mouseY - SH_Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-6) { dx = 0; dy = -1; len = 1; }
        var ax = dx / len;
        var ay = dy / len;
        _pX = SH_X + ax * (R + 8);
        _pY = SH_Y + ay * (R + 8);
        _pVX = ax * PROJ_SPEED;
        _pVY = ay * PROJ_SPEED;
        _pColor = _currentColor;
        _pActive = true;
        _currentColor = _nextColor;
        _nextColor = _rnd.Next(Palette.Length);
    }

    private void Tick()
    {
        if (_over || _won) return;

        _chainX += CHAIN_SPEED;
        if (_chainX >= HOLE_X)
        {
            GameOver(Localization.Pick("链条到达洞口", "The chain reached the hole"));
            Render();
            return;
        }

        if (_pActive)
        {
            _pX += _pVX;
            _pY += _pVY;

            var bestDist = double.MaxValue;
            for (var i = 0; i < _chain.Count; i++)
            {
                var bx = _chainX - i * SPACING;
                var d = Math.Sqrt((_pX - bx) * (_pX - bx) + (_pY - TRACK_Y) * (_pY - TRACK_Y));
                if (d < bestDist) bestDist = d;
            }

            if (bestDist < R + 4)
            {
                var j = (int)Math.Round((_chainX - _pX) / SPACING);
                if (j < 0) j = 0;
                if (j > _chain.Count) j = _chain.Count;
                _chain.Insert(j, _pColor);
                _pActive = false;
                Resolve(j);
            }
            else if (_pX < -20 || _pX > CW + 20 || _pY < -20 || _pY > CH + 20)
            {
                _pActive = false;
            }
        }

        Render();
    }

    private void Resolve(int j)
    {
        var lo = j;
        var hi = j;
        while (lo > 0 && _chain[lo - 1] == _pColor) lo--;
        while (hi < _chain.Count - 1 && _chain[hi + 1] == _pColor) hi++;
        var run = hi - lo + 1;
        if (run >= 3)
        {
            _chain.RemoveRange(lo, run);
            _score += run * 10;
            AudioManager.PlayScore();
            if (_chain.Count == 0) Win();
        }
    }

    private void Win()
    {
        _won = true;
        AudioManager.PlayWin();
        Cleanup();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"通关！链条已清空，得分 {_score}。点「重开」再玩。", $"Cleared! The chain is empty, score {_score}. Tap 'Restart' to play again.");
    }

    private void GameOver(string reason)
    {
        _over = true;
        AudioManager.PlayGameOver();
        Cleanup();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"{reason}，游戏结束。得分 {_score}。点「重开」再来。", $"{reason}, game over. Score {_score}. Tap 'Restart' to play again.");
    }

    private void Cleanup()
    {
        _timer.Stop();
        if (_settings.UpdateBest("zuma", _score)) _settings.Save();
        _best = _settings.GetBest("zuma");
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) Fire();
    }

    private static void DrawCircle(Canvas c, double x, double y, double r, IBrush fill)
    {
        var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = fill };
        Canvas.SetLeft(e, x - r);
        Canvas.SetTop(e, y - r);
        c.Children.Add(e);
    }

    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        var track = new Line
        {
            StartPoint = new Point(10, TRACK_Y),
            EndPoint = new Point(HOLE_X, TRACK_Y),
            Stroke = Brush.Parse("#37474F"),
            StrokeThickness = 4
        };
        _canvas.Children.Add(track);
        DrawCircle(_canvas, HOLE_X, TRACK_Y, R + 4, Brush.Parse("#000000"));

        for (var i = 0; i < _chain.Count; i++)
        {
            var x = _chainX - i * SPACING;
            if (x < -SPACING || x > CW + SPACING) continue;
            DrawCircle(_canvas, x, TRACK_Y, R, PaletteBrushes[_chain[i]]);
        }

        var dx = _mouseX - SH_X;
        var dy = _mouseY - SH_Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        var ax = len > 0 ? dx / len : 0;
        var ay = len > 0 ? dy / len : -1;
        var barrel = new Line
        {
            StartPoint = new Point(SH_X, SH_Y),
            EndPoint = new Point(SH_X + ax * 36, SH_Y + ay * 36),
            Stroke = Brush.Parse("#B0BEC5"),
            StrokeThickness = 8,
            StrokeLineCap = PenLineCap.Round
        };
        _canvas.Children.Add(barrel);
        DrawCircle(_canvas, SH_X, SH_Y, R + 6, Brush.Parse("#455A64"));
        DrawCircle(_canvas, SH_X, SH_Y, R, PaletteBrushes[_currentColor]);
        DrawCircle(_canvas, SH_X + 34, SH_Y + 20, R - 3, PaletteBrushes[_nextColor]);

        if (_pActive)
            DrawCircle(_canvas, _pX, _pY, R, PaletteBrushes[_pColor]);

        if (_over || _won)
        {
            var ov = new Rectangle
            {
                Width = CW,
                Height = CH,
                Fill = Brush.Parse("#000000"),
                Opacity = 0.55
            };
            Canvas.SetLeft(ov, 0);
            Canvas.SetTop(ov, 0);
            _canvas.Children.Add(ov);
            var msg = new TextBlock
            {
                Text = _won ? Localization.Pick($"通关！得分 {_score}", $"Cleared! Score {_score}") : Localization.Pick($"游戏结束 得分 {_score}", $"Game Over Score {_score}"),
                FontSize = 22,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White
            };
            Canvas.SetLeft(msg, CW / 2 - 95);
            Canvas.SetTop(msg, CH / 2 - 16);
            _canvas.Children.Add(msg);
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分 {_score}   最高 {_best}", $"Score {_score}   Best {_best}");
    }
}
