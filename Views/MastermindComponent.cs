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
using System.Linq;
using GameIsland.Audio;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-001A-4AAA-8AAA-00000000001A", "Mastermind 猜数字密码", description: "根据 A/B 提示推理四位密码 / Deduce the 4-digit code from A/B hints")]
public class MastermindComponent : ComponentBase
{
    private const int Digits = 4;     // 密码位数
    private const int MaxVal = 6;     // 每位可选 1-6

    private readonly int[] _secret = new int[Digits];      // 系统密码
    private readonly int[] _guess = new int[Digits];       // 玩家当前选择
    private int _guesses;                                  // 已提交次数
    private bool _won;                                     // 是否已破解
    private int _focusPos;                                 // 键盘聚焦的位置 (0-3)

    private readonly GameSettings _settings = GameSettings.Load();

    private TextBlock? _bestText;
    private TextBlock? _guessText;
    private TextBlock? _statusText;
    private readonly TextBlock?[] _digitText = new TextBlock?[Digits];
    private readonly Border?[] _digitBox = new Border?[Digits];
    private StackPanel? _historyPanel;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        NewGame();

        this.Focusable = true;
        this.PointerPressed += (_, _) => this.Focus();
        this.Unloaded += (s, e) => { };
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 6, Margin = new Thickness(8) };

        // 顶部：最佳次数 / 当前次数 / 重开
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _bestText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _guessText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#555555"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_bestText);
        header.Children.Add(_guessText);

        var restart = new Button
        {
            Content = Localization.Pick("重开", "Restart"),
            FontSize = 10,
            Padding = new Thickness(6, 2),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(4)
        };
        restart.Click += (_, _) => NewGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 四个数字选择区
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };
        for (var i = 0; i < Digits; i++)
        {
            var box = new Border
            {
                Width = 38,
                Height = 50,
                CornerRadius = new CornerRadius(6),
                Background = Brush.Parse("#ECEFF1"),
                BorderBrush = Brush.Parse("#B0BEC5"),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var col = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            var minus = new Button
            {
                Content = "−",
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Width = 30,
                Height = 16,
                Padding = new Thickness(0),
                Background = Brush.Parse("#CFD8DC"),
                CornerRadius = new CornerRadius(3)
            };
            var idx = i;
            minus.Click += (_, _) => ChangeDigit(idx, -1);
            var num = new TextBlock
            {
                Text = "1",
                FontSize = 18,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse("#37474F"),
                TextAlignment = TextAlignment.Center
            };
            var plus = new Button
            {
                Content = "+",
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Width = 30,
                Height = 16,
                Padding = new Thickness(0),
                Background = Brush.Parse("#CFD8DC"),
                CornerRadius = new CornerRadius(3)
            };
            plus.Click += (_, _) => ChangeDigit(idx, +1);
            col.Children.Add(minus);
            col.Children.Add(num);
            col.Children.Add(plus);
            box.Child = col;
            box.PointerPressed += (_, _) =>
            {
                _focusPos = idx;
                HighlightFocus();
                this.Focus();
            };
            _digitText[i] = num;
            _digitBox[i] = box;
            row.Children.Add(box);
        }
        root.Children.Add(row);

        // 提交
        var submit = new Button
        {
            Content = Localization.Pick("提交", "Submit"),
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Width = 80,
            Height = 30,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brush.Parse("#42A5F5"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(5)
        };
        submit.Click += (_, _) => SubmitGuess();
        root.Children.Add(submit);

        // 提示
        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(_statusText);

        // 历史
        var histTitle = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#666666"),
            Margin = new Thickness(0, 4, 0, 0),
            Text = Localization.Pick("猜测记录", "Guess history")
        };
        root.Children.Add(histTitle);
        _historyPanel = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 0) };
        root.Children.Add(_historyPanel);

        Content = root;
    }

    private void ChangeDigit(int pos, int delta)
    {
        if (_won) return;
        AudioManager.PlayMove();
        _focusPos = pos;
        _guess[pos] += delta;
        if (_guess[pos] > MaxVal) _guess[pos] = 1;
        if (_guess[pos] < 1) _guess[pos] = MaxVal;
        if (_digitText[pos] != null) _digitText[pos]!.Text = _guess[pos].ToString();
        HighlightFocus();
    }

    private void HighlightFocus()
    {
        for (var i = 0; i < Digits; i++)
        {
            if (_digitBox[i] == null) continue;
            _digitBox[i]!.BorderBrush = i == _focusPos
                ? Brush.Parse("#1E88E5")
                : Brush.Parse("#B0BEC5");
            _digitBox[i]!.BorderThickness = i == _focusPos
                ? new Thickness(2)
                : new Thickness(1);
        }
    }

    private void NewGame()
    {
        var rnd = new Random();
        var pool = new List<int> { 1, 2, 3, 4, 5, 6 };
        for (var i = 0; i < Digits; i++)
        {
            var pick = rnd.Next(pool.Count);
            _secret[i] = pool[pick];
            pool.RemoveAt(pick);
        }
        for (var i = 0; i < Digits; i++)
        {
            _guess[i] = 1;
            if (_digitText[i] != null) _digitText[i]!.Text = "1";
        }
        _guesses = 0;
        _won = false;
        _focusPos = 0;
        _historyPanel?.Children.Clear();
        HighlightFocus();
        UpdateHeader();
        if (_statusText != null) _statusText.Text = Localization.Pick("选择 4 位数字（1-6 互不重复），提交后根据提示推理密码。", "Pick 4 digits (1-6, all different), then submit to deduce the code from the hints.");
    }

    private void SubmitGuess()
    {
        if (_won) return;

        AudioManager.PlayMove();
        var a = 0;
        for (var i = 0; i < Digits; i++)
            if (_guess[i] == _secret[i]) a++;

        // 数字正确但位置错误：两个序列的公共不同数字数 - a
        var common = _guess.Intersect(_secret).Count();
        var b = common - a;

        _guesses++;
        var hint = $"{a}A {b}B";
        AddHistory(string.Join(" ", _guess), hint);
        UpdateHeader();

        if (a == Digits)
        {
            _won = true;
            AudioManager.PlayWin();
            if (_statusText != null)
                _statusText.Text = Localization.Pick($"破解成功！用了 {_guesses} 次。", $"Cracked! Used {_guesses} tries.");
            // 次数越少越好：存 guesses 正数，取较小者
            _settings.UpdateBestMin("mastermind", _guesses);
            _settings.Save();
            UpdateHeader();
        }
        else if (_statusText != null)
        {
            _statusText.Text = Localization.Pick($"本次 {hint}：A=位置数字都对，B=数字对位置错。继续推理。", $"This round {hint}: A = right digit & position, B = right digit wrong position. Keep deducing.");
        }
    }

    private void AddHistory(string digits, string hint)
    {
        if (_historyPanel == null) return;
        var line = new TextBlock
        {
            FontSize = 11,
            Foreground = Brush.Parse("#37474F"),
            Text = $"{digits}   →   {hint}"
        };
        _historyPanel.Children.Insert(0, line); // 最新在上
    }

    private void UpdateHeader()
    {
        if (_bestText != null)
        {
            var best = _settings.GetBest("mastermind");
            _bestText.Text = best == 0 ? Localization.Pick("最佳: —", "Best: —") : Localization.Pick($"最佳: {best} 次", $"Best: {best}");
        }
        if (_guessText != null)
            _guessText.Text = Localization.Pick($"已猜: {_guesses} 次", $"Guessed: {_guesses}");
    }
}
