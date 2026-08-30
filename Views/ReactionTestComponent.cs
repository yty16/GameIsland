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
using System;
using System.Diagnostics;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-000E-4AAA-8AAA-00000000000E", "Reaction Test 反应速度测试", description: "变绿瞬间点击，测你的反应毫秒 / Click the instant it turns green; measure your reaction in ms")]
public class ReactionTestComponent : ComponentBase
{
    private enum Phase { Idle, Waiting, Go }

    private Phase _phase = Phase.Idle;
    private readonly Stopwatch _sw = new();
    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rng = new();

    private Border? _tapArea;
    private TextBlock? _titleText;
    private TextBlock? _hintText;
    private TextBlock? _resultText;
    private TextBlock? _bestText;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += OnTimerTick;
        UpdateBest();
    }

    private void BuildUI()
    {
        var root = new StackPanel { Spacing = 8, Margin = new Thickness(8) };

        _titleText = new TextBlock
        {
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#333333"),
            Text = Localization.Pick("反应速度测试", "Reaction Speed Test"),
            TextAlignment = TextAlignment.Center
        };
        root.Children.Add(_titleText);

        _tapArea = new Border
        {
            Height = 120,
            CornerRadius = new CornerRadius(8),
            Background = Brush.Parse("#E0E0E0"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var tapPanel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 4
        };
        _hintText = new TextBlock
        {
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#333333"),
            Text = Localization.Pick("点击开始", "Tap to start"),
            TextAlignment = TextAlignment.Center
        };
        _resultText = new TextBlock
        {
            FontSize = 14,
            Foreground = Brush.Parse("#333333"),
            Text = Localization.Pick("本次：—", "This round: —"),
            TextAlignment = TextAlignment.Center
        };
        tapPanel.Children.Add(_hintText);
        tapPanel.Children.Add(_resultText);
        _tapArea.Child = tapPanel;
        _tapArea.PointerPressed += (_, _) => OnTap();
        root.Children.Add(_tapArea);

        _bestText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            Text = Localization.Pick("最佳：—", "Best: —"),
            TextAlignment = TextAlignment.Center
        };
        root.Children.Add(_bestText);

        Content = root;
    }

    private void OnTap()
    {
        switch (_phase)
        {
            case Phase.Idle:
                StartWaiting();
                break;
            case Phase.Go:
                Finish();
                break;
            case Phase.Waiting:
                // 太早点击
                _timer.Stop();
                AudioManager.PlayHit();
                _phase = Phase.Idle;
                SetArea("#E0E0E0", "#333333");
                if (_hintText != null) _hintText.Text = "点击开始";
                if (_resultText != null) _resultText.Text = Localization.Pick("太早了！等变绿再点", "Too early! Wait for green");
                break;
        }
    }

    private void StartWaiting()
    {
        _phase = Phase.Waiting;
        SetArea("#9E9E9E", "#FFFFFF");
        if (_hintText != null) _hintText.Text = Localization.Pick("等待…不要急", "Wait… don't rush");
        if (_resultText != null) _resultText.Text = "本次：—";
        var delay = _rng.Next(1500, 4001); // 1500-4000ms
        _timer.Interval = TimeSpan.FromMilliseconds(delay);
        _timer.Start();
        AudioManager.PlayMove();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (_phase != Phase.Waiting) return;
        _phase = Phase.Go;
        _sw.Restart();
        SetArea("#2E7D32", "#FFFFFF");
        if (_hintText != null) _hintText.Text = Localization.Pick("快点击！", "Tap now!");
    }

    private void Finish()
    {
        _sw.Stop();
        var ms = (int)_sw.ElapsedMilliseconds;
        _phase = Phase.Idle;
        SetArea("#2E7D32", "#FFFFFF");
        if (_hintText != null) _hintText.Text = "点击开始";
        if (_resultText != null) _resultText.Text = Localization.Pick($"你的反应：{ms} ms", $"Your reaction: {ms} ms");
        AudioManager.PlayScore();

        if (_settings.ReactionBestMs == 0 || ms < _settings.ReactionBestMs)
        {
            _settings.ReactionBestMs = ms;
            _settings.Save();
        }
        UpdateBest();
    }

    private void UpdateBest()
    {
        if (_bestText != null)
            _bestText.Text = _settings.ReactionBestMs == 0
                ? Localization.Pick("最佳：—", "Best: —")
                : Localization.Pick($"最佳：{_settings.ReactionBestMs} ms", $"Best: {_settings.ReactionBestMs} ms");
    }

    private void SetArea(string bg, string fg)
    {
        if (_tapArea != null) _tapArea.Background = Brush.Parse(bg);
        if (_hintText != null) _hintText.Foreground = Brush.Parse(fg);
        if (_resultText != null) _resultText.Foreground = Brush.Parse(fg);
    }
}
