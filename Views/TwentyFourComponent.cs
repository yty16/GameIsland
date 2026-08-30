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
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo("A1B2C3D4-0026-4AAA-8AAA-000000000026", "Twenty Four 数字二十四点", description: "用 + - × ÷ ( ) 把 4 个数字凑成 24 / Make 24 from four numbers with + - × ÷ ( )")]
public class TwentyFourComponent : ComponentBase
{
    private const double FieldW = 360;
    private const double TickMs = 33;
    private const int FlashMax = 16;       // 绿/红闪光帧
    private const int ShakeMax = 12;       // 答错抖动帧
    private const int PulseMax = 8;        // 数字卡片点击脉冲帧
    private const int ToastMax = 30;       // 答对/答错弹窗提示帧
    private const int ClearDelay = 26;     // 答对后自动下一题延迟

    private sealed class Card
    {
        public Border Box = null!;
        public TextBlock Num = null!;
        public int Value;
        public bool Used;
    }

    private readonly DispatcherTimer _timer = new();
    private readonly GameSettings _settings = GameSettings.Load();
    private readonly Random _rng = new();

    private int _score;
    private int _solved;
    private double _remaining;
    private double _roundTime;
    private int[] _nums = { 1, 1, 1, 1 };

    private bool _playing;
    private bool _paused = true;
    private bool _clearing;
    private int _clearTicks;

    private readonly List<Card> _cards = new();
    private readonly List<(Border b, int age)> _pulses = new();
    private readonly List<(TextBlock tb, double x, double y, int age)> _floats = new();

    private int _flashTicks;
    private int _shakeTicks;
    private int _toastTicks;

    private TextBlock? _scoreText;
    private TextBlock? _statusText;
    private TextBlock? _hintText;
    private TextBox _exprText = null!;
    private Border? _exprBox;
    private Border? _cardsRow;
    private Border? _barTrack;
    private Border? _barFill;
    private TextBlock? _timeLabel;
    private Border? _flash;
    private TextBlock? _toast;
    private Canvas? _fx;
    private Grid? _mainGrid;

    private Border? _overlay;
    private TextBlock? _overlayTitle;
    private TextBlock? _overlaySub;
    private Button? _overlayBtn;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Tick += (_, _) => Tick();
        _timer.Interval = TimeSpan.FromMilliseconds(TickMs);
        _timer.Start();
        ShowStartOverlay();
        UpdateHud();
        this.Unloaded += (_, _) => { _timer.Stop(); };
    }

    // ---------- UI ----------
    private void BuildUI()
    {
        _mainGrid = new Grid();

        var root = new StackPanel { Spacing = 8, Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Center };

        // 顶栏：得分 + 重新开局
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        _scoreText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#2B2B2B"),
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(_scoreText);

        var restart = new Button
        {
            Content = Localization.Pick("重新开局", "Restart"),
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse("#E9ECEF"),
            Foreground = Brush.Parse("#333333"),
            CornerRadius = new CornerRadius(5)
        };
        restart.Click += (_, _) => NewGame();
        header.Children.Add(restart);
        root.Children.Add(header);

        // 倒计时进度条
        var barRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        _barTrack = new Border
        {
            Width = FieldW - 16,
            Height = 14,
            CornerRadius = new CornerRadius(7),
            Background = Brush.Parse("#E9ECEF"),
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true
        };
        _barFill = new Border
        {
            Width = FieldW - 16,
            Height = 14,
            CornerRadius = new CornerRadius(7),
            Background = Brush.Parse("#69DB7C"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _barTrack.Child = _barFill;
        _timeLabel = new TextBlock { FontSize = 12, Width = 42, Foreground = Brush.Parse("#777777"), VerticalAlignment = VerticalAlignment.Center };
        barRow.Children.Add(_barTrack);
        barRow.Children.Add(_timeLabel);
        root.Children.Add(barRow);

        // 4 个数字卡片
        _cardsRow = new Border { HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent };
        var cardsStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4) };
        for (var i = 0; i < 4; i++)
        {
            var box = new Border
            {
                Width = 64,
                Height = 84,
                CornerRadius = new CornerRadius(12),
                Background = Brush.Parse("#4DABF7"),
                BorderBrush = Brush.Parse("#1C7ED6"),
                BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            var num = new TextBlock
            {
                FontSize = 30,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            box.Child = num;
            var idx = i;
            box.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                OnCardClick(idx);
            };
            _cards.Add(new Card { Box = box, Num = num, Value = 1 });
            cardsStack.Children.Add(box);
        }
        _cardsRow.Child = cardsStack;
        root.Children.Add(_cardsRow);

        // 算式输入框
        _exprBox = new Border
        {
            Width = FieldW - 16,
            Height = 46,
            CornerRadius = new CornerRadius(8),
            Background = Brush.Parse("#FFFFFF"),
            BorderBrush = Brush.Parse("#CED4DA"),
            BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipToBounds = true
        };
        _exprText = new TextBox
        {
            FontSize = 20,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#212529"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 10, 0),
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Watermark = Localization.Pick("点击数字 / 运算符或直接输入算式…", "Tap numbers / operators or type the expression…")
        };
        _exprBox.Child = _exprText;
        root.Children.Add(_exprBox);

        // 提示文字
        _hintText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#868E96"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = FieldW
        };
        root.Children.Add(_hintText);

        // 运算符按钮行
        var opRow = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = FieldW, Margin = new Thickness(0, 2) };
        foreach (var op in new[] { "+", "-", "×", "÷", "(", ")", "⌫" })
        {
            var b = MakeBtn(op, 40, op == "⌫" ? "#FFE3E3" : "#F1F3F5", "#333");
            b.Click += (_, _) => OnOp(op);
            opRow.Children.Add(b);
        }
        root.Children.Add(opRow);

        // 动作按钮行
        var actRow = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = FieldW };
        var submit = MakeBtn("提交答案", 0, "#37B24D", "#FFFFFF", 96);
        submit.Click += (_, _) => OnSubmit();
        var clear = MakeBtn("清空", 0, "#E9ECEF", "#333", 64);
        clear.Click += (_, _) => ClearExpr();
        var swap = MakeBtn("换一组", 0, "#E9ECEF", "#333", 64);
        swap.Click += (_, _) => NewRound();
        var hint = MakeBtn("提示", 0, "#FFF3BF", "#664D03", 64);
        hint.Click += (_, _) => ShowHint();
        actRow.Children.Add(submit);
        actRow.Children.Add(clear);
        actRow.Children.Add(swap);
        actRow.Children.Add(hint);
        root.Children.Add(actRow);

        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#8A8A8A"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = FieldW
        };
        root.Children.Add(_statusText);

        // 算式输入框本身接收键盘输入（TextBox 默认行为）
        this.Focusable = true;

        Grid.SetRow(root, 0);
        _mainGrid.Children.Add(root);

        // 闪光层（覆盖整个区域，不拦截点击）
        _flash = new Border
        {
            Background = Brushes.Transparent,
            Opacity = 0,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _mainGrid.Children.Add(_flash);

        // 飘字 / 弹窗提示层
        _fx = new Canvas
        {
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _toast = new TextBlock
        {
            FontSize = 26,
            FontWeight = FontWeight.Bold,
            TextAlignment = TextAlignment.Center,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _fx.Children.Add(_toast);
        _mainGrid.Children.Add(_fx);

        // 全屏开始 / 结束遮罩
        _overlay = new Border
        {
            Background = Brush.Parse("#000000"),
            Opacity = 0.72,
            IsVisible = false,
            IsHitTestVisible = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var ovStack = new StackPanel { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _overlayTitle = new TextBlock { FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextAlignment = TextAlignment.Center };
        _overlaySub = new TextBlock { FontSize = 13, Foreground = Brush.Parse("#D5D5D5"), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = FieldW };
        _overlayBtn = new Button
        {
            FontSize = 14,
            Padding = new Thickness(20, 7),
            Background = Brush.Parse("#4DABF7"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        ovStack.Children.Add(_overlayTitle);
        ovStack.Children.Add(_overlaySub);
        ovStack.Children.Add(_overlayBtn);
        _overlay.Child = ovStack;
        _mainGrid.Children.Add(_overlay);

        Content = _mainGrid;
    }

    private static Button MakeBtn(string text, int w, string bg, string fg, int? fixedW = null)
    {
        return new Button
        {
            Content = text,
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(10, 5),
            Margin = new Thickness(3),
            Width = fixedW ?? w,
            MinWidth = w == 0 ? 0 : w,
            Background = Brush.Parse(bg),
            Foreground = Brush.Parse(fg),
            CornerRadius = new CornerRadius(6)
        };
    }

    // ---------- 出题 / 流程 ----------
    private static int RoundTimeFor(int solved) => Math.Max(60 - solved * 3, 30);

    private void NewGame()
    {
        _score = 0;
        _solved = 0;
        _playing = true;
        _paused = false;
        _clearing = false;
        if (_overlay != null) _overlay.IsVisible = false;
        NewRound();
        FocusExpr();
    }

    private void NewRound()
    {
        if (!_playing) _playing = true;
        _paused = false;
        _clearing = false;
        _roundTime = RoundTimeFor(_solved);
        _remaining = _roundTime;
        GenerateSolvable();
        ClearExpr();
        if (_hintText != null) _hintText.Text = "";
        UpdateHud();
    }

    private void GenerateSolvable()
    {
        for (var attempt = 0; attempt < 400; attempt++)
        {
            var a = _rng.Next(1, 14);
            var b = _rng.Next(1, 14);
            var c = _rng.Next(1, 14);
            var d = _rng.Next(1, 14);
            if (Solve(new List<(double, string)>
                { (a, a.ToString()), (b, b.ToString()), (c, c.ToString()), (d, d.ToString()) }, out _))
            {
                _nums = new[] { a, b, c, d };
                for (var i = 0; i < 4; i++)
                {
                    _cards[i].Value = _nums[i];
                    _cards[i].Num.Text = _nums[i].ToString();
                    ResetCardStyle(i);
                }
                return;
            }
        }
        // 极端兜底：已知可解组合
        _nums = new[] { 4, 4, 4, 4 };
        for (var i = 0; i < 4; i++)
        {
            _cards[i].Value = _nums[i];
            _cards[i].Num.Text = _nums[i].ToString();
            ResetCardStyle(i);
        }
    }

    private void ResetCardStyle(int i)
    {
        var card = _cards[i];
        card.Used = false;
        card.Box.Background = Brush.Parse("#4DABF7");
        card.Box.BorderBrush = Brush.Parse("#1C7ED6");
        card.Box.Opacity = 1;
        card.Box.RenderTransform = null;
        card.Num.Foreground = Brushes.White;
    }

    // ---------- 交互 ----------
    private void OnCardClick(int i)
    {
        if (_paused || !_playing || _clearing) return;
        AppendExpr(_nums[i].ToString());
        _pulses.Add((_cards[i].Box, 0));
        AudioManager.PlayClick();
        FocusExpr();
    }

    private void OnOp(string op)
    {
        if (_paused || !_playing || _clearing) return;
        if (op == "⌫")
        {
            Backspace();
            FocusExpr();
            return;
        }
        AppendExpr(op);
        AudioManager.PlayClick();
        FocusExpr();
    }

    private void AppendExpr(string s)
    {
        _exprText.Text += s;
    }

    private void FocusExpr() => _exprText.Focus();

    private void Backspace()
    {
        var text = _exprText.Text ?? "";
        if (text.Length == 0) return;
        _exprText.Text = text.Substring(0, text.Length - 1);
    }

    private void ClearExpr()
    {
        _exprText.Text = "";
        for (var i = 0; i < 4; i++) ResetCardStyle(i);
    }

    private void OnSubmit()
    {
        if (_paused || !_playing || _clearing) return;
        var expr = (_exprText.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(expr))
        {
            Wrong(Localization.Pick("先输入算式", "Enter an expression first"));
            return;
        }

        // 必须使用全部 4 个数字各一次
        var used = ExtractNumbers(expr);
        if (used.Count != 4)
        {
            Wrong(Localization.Pick("要用到全部 4 个数字哦", "Use all four numbers"));
            return;
        }
        if (!SameMultiset(used, _nums))
        {
            Wrong(Localization.Pick("必须恰好用给出的 4 个数字各一次", "Use each of the four given numbers exactly once"));
            return;
        }

        var evalStr = expr.Replace("×", "*").Replace("÷", "/");
        if (!Calc(evalStr, out var val) || Math.Abs(val - 24) > 1e-6)
        {
            Wrong(Localization.Pick("结果不是 24，再试试", "Not 24, try again"));
            return;
        }

        // 答对
        _score += 10;
        _solved++;
        _settings.UpdateBest("twentyfour", _score);
        _settings.Save();
        AudioManager.PlayCorrect();
        Flash("#37B24D");
        Toast(Localization.Pick("答对了！+10", "Correct! +10"), Brush.Parse("#37B24D"));
        SpawnFloat(Localization.Pick("+10", "+10"), "#37B24D");
        _clearing = true;
        _paused = true;
        _clearTicks = ClearDelay;
        UpdateHud();
    }

    // 从算式文本中提取所有数字（支持多位），用于校验是否恰好用了给定的 4 个数字
    private static List<int> ExtractNumbers(string s)
    {
        var list = new List<int>();
        var cur = 0;
        var has = false;
        foreach (var ch in s)
        {
            if (char.IsDigit(ch))
            {
                cur = cur * 10 + (ch - '0');
                has = true;
            }
            else if (has)
            {
                list.Add(cur);
                cur = 0;
                has = false;
            }
        }
        if (has) list.Add(cur);
        return list;
    }

    private static bool SameMultiset(List<int> a, int[] b)
    {
        if (a.Count != b.Length) return false;
        var sa = new List<int>(a); sa.Sort();
        var sb = new List<int>(b); sb.Sort();
        for (var i = 0; i < sa.Count; i++)
            if (sa[i] != sb[i]) return false;
        return true;
    }

    private void Wrong(string msg)
    {
        AudioManager.PlayDrop();
        Flash("#E03131");
        Toast(msg, Brush.Parse("#E03131"));
        _shakeTicks = ShakeMax;
        UpdateHud();
    }

    private void ShowHint()
    {
        if (!_playing) return;
        if (Solve(ToItems(), out var sol))
        {
            if (_hintText != null)
                _hintText.Text = Localization.Pick($"提示：{sol} = 24", $"Hint: {sol} = 24");
        }
        else
        {
            if (_hintText != null) _hintText.Text = Localization.Pick("暂无可用解法", "No solution available");
        }
        AudioManager.PlayClick();
    }

    private List<(double, string)> ToItems()
    {
        var list = new List<(double, string)>();
        foreach (var n in _nums)
            list.Add((n, n.ToString()));
        return list;
    }

    // ---------- 求值：递归下降 ----------
    private bool Calc(string expr, out double result)
    {
        result = 0;
        var s = expr;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var pos = 0;
        try
        {
            if (!Expr(ref s, ref pos, out result)) return false;
            return pos == s.Length;
        }
        catch
        {
            return false;
        }
    }

    private static bool Expr(ref string s, ref int pos, out double v)
    {
        if (!Term(ref s, ref pos, out v)) return false;
        while (pos < s.Length && (s[pos] == '+' || s[pos] == '-'))
        {
            var op = s[pos++];
            if (!Term(ref s, ref pos, out var r)) return false;
            v = op == '+' ? v + r : v - r;
        }
        return true;
    }

    private static bool Term(ref string s, ref int pos, out double v)
    {
        if (!Factor(ref s, ref pos, out v)) return false;
        while (pos < s.Length && (s[pos] == '*' || s[pos] == '/'))
        {
            var op = s[pos++];
            if (!Factor(ref s, ref pos, out var r)) return false;
            if (op == '*') v *= r;
            else
            {
                if (Math.Abs(r) < 1e-9) return false;
                v /= r;
            }
        }
        return true;
    }

    private static bool Factor(ref string s, ref int pos, out double v)
    {
        v = 0;
        if (pos >= s.Length) return false;
        if (s[pos] == '(')
        {
            pos++;
            if (!Expr(ref s, ref pos, out v)) return false;
            if (pos >= s.Length || s[pos] != ')') return false;
            pos++;
            return true;
        }
        if (!char.IsDigit(s[pos])) return false;
        var start = pos;
        while (pos < s.Length && char.IsDigit(s[pos])) pos++;
        v = int.Parse(s.Substring(start, pos - start));
        return true;
    }

    // ---------- 24 点求解器（保证出题有解 + 提示） ----------
    private static bool Solve(List<(double val, string expr)> items, out string solution)
    {
        solution = "";
        if (items.Count == 1)
        {
            if (Math.Abs(items[0].val - 24) < 1e-6)
            {
                solution = items[0].expr;
                return true;
            }
            return false;
        }
        for (var i = 0; i < items.Count; i++)
        {
            for (var j = 0; j < items.Count; j++)
            {
                if (i == j) continue;
                var a = items[i];
                var b = items[j];
                var rest = new List<(double, string)>();
                for (var k = 0; k < items.Count; k++)
                    if (k != i && k != j) rest.Add(items[k]);

                // a + b
                if (Solve(rest.Append((a.val + b.val, $"({a.expr}+{b.expr})")).ToList(), out solution)) return true;
                // a - b
                if (Solve(rest.Append((a.val - b.val, $"({a.expr}-{b.expr})")).ToList(), out solution)) return true;
                // a * b
                if (Solve(rest.Append((a.val * b.val, $"({a.expr}*{b.expr})")).ToList(), out solution)) return true;
                // a / b
                if (Math.Abs(b.val) > 1e-9 && Solve(rest.Append((a.val / b.val, $"({a.expr}/{b.expr})")).ToList(), out solution)) return true;
            }
        }
        return false;
    }

    // ---------- 特效 ----------
    private void Flash(string hex)
    {
        if (_flash == null) return;
        _flash.Background = Brush.Parse(hex);
        _flashTicks = FlashMax;
    }

    private void Toast(string text, IBrush color)
    {
        if (_toast == null) return;
        _toast.Text = text;
        _toast.Foreground = color;
        _toast.IsVisible = true;
        _toastTicks = ToastMax;
    }

    private void SpawnFloat(string text, string color)
    {
        if (_fx == null) return;
        var w = _fx.Bounds.Width > 1 ? _fx.Bounds.Width : FieldW;
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse(color),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Canvas.SetLeft(tb, w / 2 - 16);
        Canvas.SetTop(tb, 120);
        _fx.Children.Add(tb);
        _floats.Add((tb, w / 2, 120, 0));
    }

    // ---------- 主循环 ----------
    private void Tick()
    {
        // 闪光衰减
        if (_flashTicks > 0)
        {
            _flashTicks--;
            if (_flash != null)
            {
                _flash.Opacity = 0.33 * (_flashTicks / (double)FlashMax);
                if (_flashTicks == 0) _flash.Opacity = 0;
            }
        }

        // 弹窗提示
        if (_toastTicks > 0)
        {
            _toastTicks--;
            if (_toast != null)
            {
                _toast.Opacity = Math.Min(1, _toastTicks / 8.0);
                if (_toastTicks == 0) _toast.IsVisible = false;
            }
        }

        // 卡片脉冲
        for (var i = _pulses.Count - 1; i >= 0; i--)
        {
            var (b, age) = _pulses[i];
            var a = age + 1;
            if (a >= PulseMax)
            {
                b.RenderTransform = null;
                _pulses.RemoveAt(i);
            }
            else
            {
                var scale = 1 + 0.14 * (1 - a / (double)PulseMax);
                b.RenderTransform = new ScaleTransform(scale, scale);
                _pulses[i] = (b, a);
            }
        }

        // 答错抖动（输入框）
        if (_shakeTicks > 0)
        {
            _shakeTicks--;
            if (_exprBox != null)
            {
                if (_shakeTicks == 0) _exprBox.RenderTransform = null;
                else
                {
                    var amp = 6.0 * (_shakeTicks / (double)ShakeMax);
                    _exprBox.RenderTransform = new TranslateTransform(Math.Sin(_shakeTicks * 1.7) * amp, 0);
                }
            }
        }

        // 飘字
        for (var i = _floats.Count - 1; i >= 0; i--)
        {
            var (tb, x, y, age) = _floats[i];
            var a = age + 1;
            var ny = y - a * 0.9;
            Canvas.SetTop(tb, ny);
            tb.Opacity = Math.Max(0, 1 - a / 34.0);
            if (a >= 34)
            {
                _fx?.Children.Remove(tb);
                _floats.RemoveAt(i);
            }
            else
                _floats[i] = (tb, x, ny, a);
        }

        // 答对后自动下一题
        if (_clearing)
        {
            _clearTicks--;
            if (_clearTicks <= 0) NewRound();
            return;
        }

        if (!_playing || _paused) return;

        _remaining -= TickMs / 1000.0;
        if (_remaining <= 0)
        {
            _remaining = 0;
            UpdateHud();
            AudioManager.PlayDrop();
            Flash("#E03131");
            Toast(Localization.Pick("时间到！", "Time's up!"), Brush.Parse("#E03131"));
            _paused = true;
            _clearing = true;
            _clearTicks = ClearDelay;
            return;
        }
        UpdateHud();
    }

    // ---------- HUD ----------
    private void UpdateHud()
    {
        if (_scoreText != null)
            _scoreText.Text = Localization.Pick(
                $"得分 {_score}　通关 {_solved}　最高 {_settings.GetBest("twentyfour")}",
                $"Score {_score}  Solved {_solved}  Best {_settings.GetBest("twentyfour")}");

        if (_barFill != null && _barTrack != null)
        {
            var frac = _roundTime > 0 ? Math.Clamp(_remaining / _roundTime, 0, 1) : 0;
            _barFill.Width = (FieldW - 16) * frac;
            _barFill.Background = frac > 0.5 ? Brush.Parse("#69DB7C")
                : frac > 0.25 ? Brush.Parse("#FFD43B") : Brush.Parse("#FF6B6B");
        }
        if (_timeLabel != null)
            _timeLabel.Text = $"{Math.Ceiling(_remaining)}s";

        if (_statusText != null && _playing && !_paused && !_clearing)
            _statusText.Text = Localization.Pick(
                "用 + - × ÷ ( ) 凑出 24，4 个数字各用一次，限时作答。",
                "Make 24 with + - × ÷ ( ); use each number once. Time limited.");
    }

    // ---------- 遮罩 ----------
    private void ShowStartOverlay()
    {
        _playing = false;
        _paused = true;
        if (_overlayBtn != null) _overlayBtn.IsVisible = true;
        if (_overlayTitle != null) _overlayTitle.Text = Localization.Pick("数字二十四点", "Twenty Four");
        if (_overlaySub != null) _overlaySub.Text = Localization.Pick(
            "随机给出 4 个 1–13 的数字，用 + - × ÷ ( ) 组成算式使其等于 24。\n四个数字必须各用一次，限时作答，超时本组作废换下一组。",
            "Four random numbers 1–13. Combine them with + - × ÷ ( ) to make 24.\nUse each number once; time limit per round; timeout loads a new set.");
        if (_overlayBtn != null)
        {
            _overlayBtn.Content = Localization.Pick("开始游戏", "Start Game");
            _overlayBtn.Click -= OnOverlayStart;
            _overlayBtn.Click -= OnOverlayRestart;
            _overlayBtn.Click += OnOverlayStart;
        }
        if (_overlay != null) _overlay.IsVisible = true;
    }

    private void OnOverlayStart(object? sender, RoutedEventArgs e) => NewGame();
    private void OnOverlayRestart(object? sender, RoutedEventArgs e) => NewGame();
}
