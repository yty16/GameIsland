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
using GameIsland.Models;
using System.Collections.Generic;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0024-4AAA-8AAA-000000000024",
    "Space Shooter 飞机大战",
    description: "移动战机发射子弹，击落敌机 / Move your ship and fire to shoot down enemy planes")]
public class SpaceShooterComponent : ComponentBase
{
    private const double W = 320;
    private const double H = 400;
    private const double PlayerW = 28;
    private const double PlayerH = 24;
    private const double EnemyW = 26;
    private const double EnemyH = 22;
    private const double BulletW = 4;
    private const double BulletH = 10;
    private const double PlayerSpeed = 6;
    private const double EnemySpeed = 2.2;
    private const double BulletSpeed = 9;
    private const int SpawnEveryTicks = 12;
    private const int FireCooldown = 3;

    private readonly GameSettings _settings = GameSettings.Load();
    private readonly DispatcherTimer _timer = new() { Interval = System.TimeSpan.FromMilliseconds(30) };

    private readonly List<(double x, double y)> _bullets = new();
    private readonly List<(double x, double y)> _enemies = new();

    private double _playerX;
    private double _playerY;
    private int _score;
    private int _spawnCounter;
    private int _fireCooldown;
    private bool _over;

    private bool _holdLeft, _holdRight, _holdUp, _holdDown;

    private Canvas? _canvas;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    public SpaceShooterComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => _timer.Stop();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        this.KeyDown += OnKeyDown;
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        StartGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 4, Margin = new Thickness(4) };

        // 顶部：分数 + 重开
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

        // 屏幕方向按钮 + 开火
        var up = MakeBtn("↑");
        up.Click += (_, _) => Move(0, -14);
        var down = MakeBtn("↓");
        down.Click += (_, _) => Move(0, 14);
        var left = MakeBtn("←");
        left.Click += (_, _) => Move(-14, 0);
        var right = MakeBtn("→");
        right.Click += (_, _) => Move(14, 0);
        var fire = new Button
        {
            Content = Localization.Pick("开火", "Fire"),
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Width = 48,
            Height = 28,
            Background = Brush.Parse("#EF5350"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(4)
        };
        fire.Click += (_, _) => Fire();

        var pad = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 0) };
        pad.Children.Add(left);
        pad.Children.Add(up);
        pad.Children.Add(down);
        pad.Children.Add(right);
        pad.Children.Add(fire);
        root.Children.Add(pad);

        // 游戏画布
        _canvas = new Canvas
        {
            Width = W,
            Height = H,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#0D1B2A"),
            Margin = new Thickness(0, 2, 0, 0)
        };
        root.Children.Add(_canvas);

        // 触摸：飞船跟随手指，点击发射
        _canvas.PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(_canvas);
            _playerX = Clamp(p.X - PlayerW / 2, 0, W - PlayerW);
            _playerY = Clamp(p.Y - PlayerH / 2, 0, H - PlayerH);
            Render();
        };
        _canvas.PointerPressed += (_, e) =>
        {
            var p = e.GetPosition(_canvas);
            _playerX = Clamp(p.X - PlayerW / 2, 0, W - PlayerW);
            _playerY = Clamp(p.Y - PlayerH / 2, 0, H - PlayerH);
            Render();
            Fire();
        };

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

    private static Button MakeBtn(string label) => new()
    {
        Content = label,
        FontSize = 16,
        FontWeight = FontWeight.Bold,
        Width = 32,
        Height = 28,
        Background = Brush.Parse("#263238"),
        Foreground = Brushes.White,
        CornerRadius = new CornerRadius(4)
    };

    private void StartGame()
    {
        _bullets.Clear();
        _enemies.Clear();
        _playerX = (W - PlayerW) / 2;
        _playerY = H - PlayerH - 16;
        _score = 0;
        _spawnCounter = 0;
        _fireCooldown = 0;
        _over = false;
        _holdLeft = _holdRight = _holdUp = _holdDown = false;
        _timer.Start();
        Render();
    }

    private void Move(double dx, double dy)
    {
        if (_over) return;
        _playerX = Clamp(_playerX + dx, 0, W - PlayerW);
        _playerY = Clamp(_playerY + dy, 0, H - PlayerH);
        Render();
    }

    private void Fire()
    {
        if (_over || _fireCooldown > 0) return;
        _bullets.Add((_playerX + PlayerW / 2 - BulletW / 2, _playerY - BulletH));
        _fireCooldown = FireCooldown;
        AudioManager.PlayFlap();
    }

    private void Tick()
    {
        if (_over) return;

        if (_fireCooldown > 0) _fireCooldown--;

        // 玩家移动（按住方向键）
        var dx = 0.0;
        var dy = 0.0;
        if (_holdLeft) dx -= PlayerSpeed;
        if (_holdRight) dx += PlayerSpeed;
        if (_holdUp) dy -= PlayerSpeed;
        if (_holdDown) dy += PlayerSpeed;
        if (dx != 0 || dy != 0)
        {
            _playerX = Clamp(_playerX + dx, 0, W - PlayerW);
            _playerY = Clamp(_playerY + dy, 0, H - PlayerH);
        }

        // 子弹上移
        for (var i = _bullets.Count - 1; i >= 0; i--)
        {
            var b = _bullets[i];
            b.y -= BulletSpeed;
            if (b.y + BulletH < 0) { _bullets.RemoveAt(i); continue; }
            _bullets[i] = b;
        }

        // 敌机下落 + 生成
        _spawnCounter++;
        if (_spawnCounter >= SpawnEveryTicks)
        {
            _spawnCounter = 0;
            var rnd = new System.Random();
            var ex = rnd.NextDouble() * (W - EnemyW);
            _enemies.Add((ex, -EnemyH));
        }
        for (var i = _enemies.Count - 1; i >= 0; i--)
        {
            var en = _enemies[i];
            en.y += EnemySpeed;
            _enemies[i] = en;
            // 到达底部
            if (en.y + EnemyH >= H) { GameOver(); return; }
            // 撞到玩家
            if (Hit(en.x, en.y, EnemyW, EnemyH, _playerX, _playerY, PlayerW, PlayerH)) { GameOver(); return; }
        }

        // 子弹击中敌机
        for (var i = _bullets.Count - 1; i >= 0; i--)
        {
            var b = _bullets[i];
            for (var j = _enemies.Count - 1; j >= 0; j--)
            {
                var en = _enemies[j];
                if (Hit(b.x, b.y, BulletW, BulletH, en.x, en.y, EnemyW, EnemyH))
                {
                    _bullets.RemoveAt(i);
                    _enemies.RemoveAt(j);
                    _score++;
                    AudioManager.PlayScore();
                    break;
                }
            }
        }

        Render();
    }

    private static bool Hit(double ax, double ay, double aw, double ah,
                            double bx, double by, double bw, double bh)
    {
        return ax < bx + bw && ax + aw > bx && ay < by + bh && ay + ah > by;
    }

    private static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;

    private void GameOver()
    {
        _over = true;
        AudioManager.PlayGameOver();
        _timer.Stop();
        var best = _settings.GetBest("spaceshooter");
        var isNew = _settings.UpdateBest("spaceshooter", _score);
        _settings.Save();
        if (_statusText != null)
            _statusText.Text = Localization.Pick($"游戏结束！得分 {_score} (最高 {_settings.GetBest("spaceshooter")}){(isNew ? Localization.Pick(" — 新纪录！", " — New record!") : "")}", $"Game over! Score {_score} (best {_settings.GetBest("spaceshooter")}){(isNew ? Localization.Pick(" — 新纪录！", " — New record!") : "")}");
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _holdLeft = true; break;
            case Key.Right: _holdRight = true; break;
            case Key.Up: _holdUp = true; break;
            case Key.Down: _holdDown = true; break;
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        switch (GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key))
        {
            case Key.Left: _holdLeft = false; break;
            case Key.Right: _holdRight = false; break;
            case Key.Up: _holdUp = false; break;
            case Key.Down: _holdDown = false; break;
            case Key.Space: Fire(); break;
        }
    }

    private void Render()
    {
        if (_canvas == null) return;
        _canvas.Children.Clear();

        // 玩家战机
        var p = new Rectangle
        {
            Width = PlayerW,
            Height = PlayerH,
            Fill = Brush.Parse("#4FC3F7"),
            RadiusX = 5,
            RadiusY = 5
        };
        Canvas.SetLeft(p, _playerX);
        Canvas.SetTop(p, _playerY);
        _canvas.Children.Add(p);

        // 敌机
        foreach (var en in _enemies)
        {
            var r = new Rectangle
            {
                Width = EnemyW,
                Height = EnemyH,
                Fill = Brush.Parse("#EF5350"),
                RadiusX = 4,
                RadiusY = 4
            };
            Canvas.SetLeft(r, en.x);
            Canvas.SetTop(r, en.y);
            _canvas.Children.Add(r);
        }

        // 子弹
        foreach (var b in _bullets)
        {
            var r = new Rectangle
            {
                Width = BulletW,
                Height = BulletH,
                Fill = Brush.Parse("#FFEB3B"),
                RadiusX = 2,
                RadiusY = 2
            };
            Canvas.SetLeft(r, b.x);
            Canvas.SetTop(r, b.y);
            _canvas.Children.Add(r);
        }

        if (_scoreText != null)
            _scoreText.Text = Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("spaceshooter")})", $"Score: {_score}  (Best: {_settings.GetBest("spaceshooter")})");

        if (_statusText != null && !_over)
            _statusText.Text = Localization.Pick("方向键移动，空格开火；也可用屏幕按钮。", "Arrow keys to move, Space to fire; on-screen buttons also work.");
    }
}
