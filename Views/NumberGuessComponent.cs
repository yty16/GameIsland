using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Models;
using System;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-002C-4AAA-8AAA-00000000002C",
    "Number Guess 猜数字",
    description: "猜 1~100 的数，提示大小，计次数 / Guess a number 1–100; hints say higher/lower, counted by attempts")]
public class NumberGuessComponent : ComponentBase
{
    private const string BestKey = "numberguess";

    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rng = new();

    private int _secret;
    private int _attempts;
    private bool _solved;

    private TextBox? _input;
    private TextBlock? _bestText;
    private TextBlock? _statusText;

    public NumberGuessComponent()
    {
        this.Focusable = true;
        this.KeyUp += OnKeyUp;
        this.PointerPressed += (_, _) => this.Focus();
        BuildUI();
        NewGame();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8), Width = 220 };

        var title = new TextBlock
        {
            Text = Localization.Pick("猜数字 (1~100)", "Number Guess (1~100)"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333")
        };
        root.Children.Add(title);

        _bestText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888")
        };
        root.Children.Add(_bestText);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _input = new TextBox
        {
            Width = 84,
            FontSize = 13,
            Watermark = Localization.Pick("输入数字", "Enter a number"),
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        _input.KeyUp += OnKeyUp;
        row.Children.Add(_input);

        var guess = new Button
        {
            Content = Localization.Pick("猜", "Guess"),
            FontSize = 12,
            Padding = new Thickness(10, 4),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        guess.Click += (_, _) => Guess();
        row.Children.Add(guess);

        var newGame = new Button
        {
            Content = Localization.Pick("新游戏", "New Game"),
            FontSize = 12,
            Padding = new Thickness(10, 4),
            Background = Brush.Parse("#E8F5E9"),
            CornerRadius = new CornerRadius(4)
        };
        newGame.Click += (_, _) => NewGame();
        row.Children.Add(newGame);
        root.Children.Add(row);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#555555"),
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        Content = root;
    }

    private void NewGame()
    {
        _secret = _rng.Next(1, 101);
        _attempts = 0;
        _solved = false;
        if (_input != null)
        {
            _input.Text = string.Empty;
            _input.IsEnabled = true;
        }
        RenderBest();
        if (_statusText != null)
            _statusText.Text = Localization.Pick("我已想好一个 1~100 的数，猜猜看吧！", "I'm thinking of a number 1~100. Take a guess!");
        this.Focus();
    }

    private void Guess()
    {
        if (_solved || _input == null) return;

        if (!int.TryParse(_input.Text, out var g))
        {
            AudioManager.PlayMove();
            if (_statusText != null) _statusText.Text = Localization.Pick("请输入一个有效的整数。", "Please enter a valid integer.");
            return;
        }
        if (g < 1 || g > 100)
        {
            AudioManager.PlayMove();
            if (_statusText != null) _statusText.Text = Localization.Pick("范围只能是 1~100。", "The number must be between 1 and 100.");
            return;
        }

        _attempts++;
        AudioManager.PlayMove();

        if (g == _secret)
        {
            _solved = true;
            AudioManager.PlayWin();
            if (_input != null) _input.IsEnabled = false;
            var isRecord = _settings.UpdateBestMin(BestKey, _attempts);
            _settings.Save();
            RenderBest();
            var best = _settings.GetBest(BestKey);
            var recordHint = isRecord ? Localization.Pick("（新纪录！）", "(New record!)") : "";
            if (_statusText != null)
                _statusText.Text = Localization.Pick($"猜对了！用了 {_attempts} 次。最佳次数 {best}。{recordHint}", $"Correct! Took {_attempts} attempts. Best: {best}.{recordHint}");
        }
        else if (g > _secret)
        {
            if (_statusText != null)
                _statusText.Text = Localization.Pick($"太大了（已猜 {_attempts} 次）。再试试。", $"Too high (guessed {_attempts} times). Try again.");
        }
        else
        {
            if (_statusText != null)
                _statusText.Text = Localization.Pick($"太小了（已猜 {_attempts} 次）。再试试。", $"Too low (guessed {_attempts} times). Try again.");
        }
    }

    private void RenderBest()
    {
        var best = _settings.GetBest(BestKey);
        if (_bestText != null)
            _bestText.Text = best > 0 ? Localization.Pick($"最佳次数: {best}", $"Best attempts: {best}") : Localization.Pick("最佳次数: --", "Best attempts: --");
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            Guess();
    }
}
