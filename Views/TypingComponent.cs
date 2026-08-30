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

[ComponentInfo(
    "A1B2C3D4-002F-4AAA-8AAA-00000000002F",
    "Typing 打字游戏",
    description: "敲击掉落字母，练打字计分 / Type the falling letters to practice typing and score points")]
public class TypingComponent : ComponentBase
{
    private const double FieldWidth = 280;
    private const double FieldHeight = 320;
    private const double LetterSize = 22;
    private const double KillLine = FieldHeight - 16;

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rng = new();

    private readonly List<Letter> _letters = new();

    private int _score;
    private int _combo;
    private int _correct;
    private int _keystrokes;
    private int _tickCount;
    private bool _over;
    private double _fallSpeed = 0.9;
    private int _spawnEvery = 45;
    private DateTime _startTime;

    private Canvas? _field;
    private TextBlock? _scoreText;
    private TextBlock? _statusText;

    public TypingComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => _timer.Stop();
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        StartGame();
    }

    private sealed class Letter
    {
        public char Ch;
        public TextBlock Block = null!;
        public double X;
        public double Y;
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

        _field = new Canvas
        {
            Width = FieldWidth,
            Height = FieldHeight,
            HorizontalAlignment = HorizontalAlignment.Center,
            Background = Brush.Parse("#0D1B2A"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        // 底部死亡线
        var line = new Border
        {
            Width = FieldWidth,
            Height = 3,
            Background = Brush.Parse("#FF5252"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Canvas.SetTop(line, KillLine);
        Canvas.SetLeft(line, 0);
        _field.Children.Add(line);
        root.Children.Add(_field);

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
        if (_field != null)
        {
            foreach (var l in _letters)
                _field.Children.Remove(l.Block);
        }
        _letters.Clear();

        _score = 0;
        _combo = 0;
        _correct = 0;
        _keystrokes = 0;
        _tickCount = 0;
        _over = false;
        _fallSpeed = 0.9;
        _spawnEvery = 45;
        _startTime = DateTime.Now;

        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.Start();
        Render();
    }

    private void SpawnLetter()
    {
        if (_field == null) return;
        var ch = (char)('A' + _rng.Next(26));
        var palette = new[]
        {
            "#FFEB3B", "#4FC3F7", "#FF8A65", "#AED581",
            "#F06292", "#BA68C8", "#FFF176", "#4DB6AC"
        };
        var block = new TextBlock
        {
            Text = ch.ToString(),
            FontSize = LetterSize,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(palette[_rng.Next(palette.Length)])
        };
        var x = _rng.NextDouble() * (FieldWidth - LetterSize - 8) + 4;
        var letter = new Letter { Ch = ch, Block = block, X = x, Y = -LetterSize };
        Canvas.SetLeft(block, x);
        Canvas.SetTop(block, letter.Y);
        _field.Children.Add(block);
        _letters.Add(letter);
    }

    private void Tick()
    {
        if (_over) return;
        _tickCount++;

        if (_tickCount % _spawnEvery == 0)
            SpawnLetter();

        for (var i = _letters.Count - 1; i >= 0; i--)
        {
            var l = _letters[i];
            l.Y += _fallSpeed;
            if (_field != null)
                Canvas.SetTop(l.Block, l.Y);

            if (l.Y >= KillLine)
            {
                GameOver();
                return;
            }
        }

        Render();
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (_over) return;
        var k = e.Key.ToString();
        if (k.Length != 1 || k[0] < 'A' || k[0] > 'Z') return;

        _keystrokes++;
        var typed = k[0];

        // 找到最靠下（Y 最大）且匹配的字母
        Letter? target = null;
        foreach (var l in _letters)
        {
            if (l.Ch == typed && (target == null || l.Y > target.Y))
                target = l;
        }

        if (target != null)
        {
            _letters.Remove(target);
            _field?.Children.Remove(target.Block);
            _score++;
            _correct++;
            _combo++;
            // 提速
            _fallSpeed = Math.Min(4.0, 0.9 + _score * 0.03);
            _spawnEvery = Math.Max(12, 45 - _score / 2);
        }
        else
        {
            _combo = 0;
        }

        Render();
    }

    private void GameOver()
    {
        _over = true;
        _timer.Stop();
        var best = _settings.GetBest("typing");
        var isNew = _settings.UpdateBest("typing", _score);
        _settings.Save();
        if (_statusText != null)
            _statusText.Text = isNew
                ? Localization.Pick($"游戏结束！得分 {_score}，刷新纪录！(原最高 {best}) 点「重开」再来。", $"Game over! Score {_score}, new record! (Previous best {best}) Tap 'Restart' to play again.")
                : Localization.Pick($"游戏结束！得分 {_score}，最高 {best}。点「重开」再来。", $"Game over! Score {_score}, best {best}. Tap 'Restart' to play again.");
    }

    private void Render()
    {
        if (_scoreText == null) return;

        var minutes = (DateTime.Now - _startTime).TotalMinutes;
        var wpm = minutes > 0.001 ? (_correct / 5.0) / minutes : 0.0;
        var acc = _keystrokes > 0 ? (double)_correct / _keystrokes * 100.0 : 100.0;

        _scoreText.Text =
            Localization.Pick($"得分: {_score}  (最高 {_settings.GetBest("typing")})  " +
            $"连击 {_combo}  WPM {wpm:F0}  准确率 {acc:F0}%",
            $"Score: {_score}  (Best {_settings.GetBest("typing")})  " +
            $"Combo {_combo}  WPM {wpm:F0}  Accuracy {acc:F0}%");

        if (_statusText != null && !_over)
            _statusText.Text = Localization.Pick("用键盘敲击最下方掉落的字母即可消除。", "Type the letter that has fallen to the bottom to clear it.");
    }
}
