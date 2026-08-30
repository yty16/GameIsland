using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using GameIsland.Audio;
using GameIsland.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GameIsland.Views;

[ComponentInfo(
    "A1B2C3D4-0005-4AAA-8AAA-000000000005",
    "Memory Cards 记忆翻牌",
    description: "翻牌配对，找出所有相同的牌 / Flip cards to match all identical pairs")]
public class MemoryCardComponent : ComponentBase
{
    // ---------- 布局与动画参数 ----------
    private const int MaxCells = 36;          // 最大格子数（6×6）
    private const double CardPx = 44;
    private const double Gap = 4;
    private const int FlipHide = 6;           // 翻转动画：收起半程 tick
    private const int FlipShow = 6;           // 展开半程 tick
    private const int ShakeTicks = 9;         // 配对失败抖动时长
    private const int FlashTicks = 14;        // 配对成功高光时长
    private const int WinFlashTicks = 18;     // 通关白闪时长
    private const int FloatTicks = 30;        // 飘字动画时长
    private const int ResolveDelayMs = 750;   // 失败翻回前停留（让玩家看清）

    // 马卡龙配色 + 对应图案（emoji 作为配对标识）
    private static readonly string[] Glyphs =
    {
        "🍎","🍌","🍇","🍉","🍓","🍒","🥝","🍑","🍍","🥕",
        "🌽","🍆","🌸","🌼","🌺","⭐","❤️","🐱"
    };
    private static readonly string[] Macaron =
    {
        "#FADADD","#FFE5B4","#FFF3B0","#D9F0C2","#C9E7F9","#E2D6F5",
        "#FAD0E0","#FFD6A5","#FDFFB6","#CAFFBF","#9BF6FF","#A0C4FF",
        "#BDB2FF","#FFC6FF","#FFADAD","#B9FBC0","#C8E7FF","#FDE4CF"
    };

    private readonly Random _rng = new();

    // 当前关卡网格
    private int _rows, _cols, _total;
    private int _level = 1;
    private int _totalSteps;
    private int _matchedPairs;
    private long _levelMs;          // 当前关用时（ms，累加 tick）
    private long _totalMs;          // 累计用时

    // 每格状态
    private readonly int[] _pair = new int[MaxCells];
    private readonly string[] _glyph = new string[MaxCells];
    private readonly IBrush[] _color = new IBrush[MaxCells];
    private readonly int[] _state = new int[MaxCells];   // 0 背面, 1 翻开, 2 已配对

    // 视觉元素
    private readonly Border[] _cards = new Border[MaxCells];
    private readonly TextBlock[] _labels = new TextBlock[MaxCells];

    // 动画状态
    private readonly bool[] _flipActive = new bool[MaxCells];
    private readonly int[] _flipPhase = new int[MaxCells];
    private readonly Action?[] _flipDone = new Action?[MaxCells];
    private readonly bool[] _flashAfter = new bool[MaxCells];
    private readonly int[] _flash = new int[MaxCells];
    private readonly int[] _shake = new int[MaxCells];

    private readonly List<int> _revealed = new();
    private int _cursor;
    private bool _busy;             // 判定/翻回期间锁输入
    private bool _dialogOpen;       // 弹窗期间锁棋盘
    private bool _started;
    private bool _memorizing;       // 记忆阶段：锁输入 + 倒计时
    private int _memorizeTicksLeft; // 记忆倒计时剩余 tick

    // 主循环
    private readonly DispatcherTimer _timer = new();
    private int _tickCount;
    private int _winFlash;
    private int _floatAge;

    // UI 引用
    private Grid? _board;
    private Grid? _overlay;
    private Border? _dialog;
    private Rectangle? _flashRect;
    private TextBlock? _floatText;
    private TextBlock? _levelText, _stepsText, _pairsText, _timeText, _statusText;
    private readonly DispatcherTimer _resolveTimer = new();

    protected override void OnInitialized()
    {
        base.OnInitialized();
        BuildUI();
        _timer.Interval = TimeSpan.FromMilliseconds(33);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        _resolveTimer.Tick += (_, _) => ResolveTimerTick();
        this.Unloaded += (_, _) => { _timer.Stop(); _resolveTimer.Stop(); };
        this.Focusable = true;
        this.PointerPressed += (_, _) => this.Focus();
        this.KeyUp += OnKeyUp;
        ShowStartDialog();
    }

    // ---------- UI 构建 ----------
    private void BuildUI()
    {
        var root = new Grid
        {
            Margin = new Thickness(8),
            RowDefinitions = new RowDefinitions("Auto,*,Auto")
        };

        // 顶栏
        var header = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        _levelText = MakeStat("关卡 1");
        _stepsText = MakeStat("步数 0");
        _pairsText = MakeStat("配对 0/0");
        _timeText = MakeStat("用时 0.0s");
        header.Children.Add(_levelText);
        header.Children.Add(_stepsText);
        header.Children.Add(_pairsText);
        header.Children.Add(_timeText);
        header.Children.Add(new Border { Width = 6, Height = 1 });
        header.Children.Add(MakeBtn("重开", () => ShowResetDialog()));
        header.Children.Add(MakeBtn("洗牌", Reshuffle));
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        // 棋盘区（棋盘 + 覆盖层）
        var area = new Grid();
        _board = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        area.Children.Add(_board);

        _overlay = new Grid { IsHitTestVisible = false };
        _flashRect = new Rectangle
        {
            Fill = Brushes.White,
            Opacity = 0,
            IsHitTestVisible = false
        };
        _overlay.Children.Add(_flashRect);
        _floatText = new TextBlock
        {
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#FFD166"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        _overlay.Children.Add(_floatText);
        _dialog = new Border
        {
            Background = Brush.Parse("#FFFFFF"),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 14),
            BorderBrush = Brush.Parse("#FFB703"),
            BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        _overlay.Children.Add(_dialog);
        area.Children.Add(_overlay);
        Grid.SetRow(area, 1);
        root.Children.Add(area);

        // 底部提示
        _statusText = new TextBlock
        {
            FontSize = 12,
            Foreground = Brush.Parse("#888888"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0)
        };
        Grid.SetRow(_statusText, 2);
        root.Children.Add(_statusText);

        Content = root;
    }

    private static TextBlock MakeStat(string text) => new()
    {
        Text = text,
        FontSize = 12,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush.Parse("#444444"),
        Margin = new Thickness(0, 0, 8, 0)
    };

    private static Button MakeBtn(string text, Action onTap)
    {
        var b = new Button
        {
            Content = text,
            FontSize = 11,
            Padding = new Thickness(8, 3),
            Background = Brush.Parse("#E3F2FD"),
            CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 0, 6, 0)
        };
        b.Click += (_, _) => onTap();
        return b;
    }

    // ---------- 关卡 / 棋盘 ----------
    private static (int rows, int cols) GridForLevel(int lvl) => lvl switch
    {
        1 => (2, 3),
        2 => (3, 4),
        3 => (4, 4),
        4 => (4, 5),
        5 => (5, 6),
        _ => (6, 6)
    };

    private void StartGame()
    {
        _level = 1;
        _totalSteps = 0;
        _totalMs = 0;
        NewLevel();
    }

    private void NewLevel()
    {
        CancelAnims();
        (_rows, _cols) = GridForLevel(_level);
        _total = _rows * _cols;
        _matchedPairs = 0;
        _levelMs = 0;
        _revealed.Clear();
        _busy = false;

        // 选取本关需要的配对数量
        var pairCount = _total / 2;
        var idxs = Enumerable.Range(0, Glyphs.Length).OrderBy(_ => _rng.Next()).Take(pairCount).ToList();
        var deck = new List<int>();
        foreach (var p in idxs) { deck.Add(p); deck.Add(p); }
        // 原地 Fisher–Yates 洗牌（无重复、每个图案恰出现两次）
        for (var i = deck.Count - 1; i > 0; i--)
        {
            var j = _rng.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        for (var i = 0; i < _total; i++)
        {
            _pair[i] = deck[i];
            _glyph[i] = Glyphs[deck[i]];
            _color[i] = Brush.Parse(Macaron[deck[i]]);
            _state[i] = 0;
        }

        BuildBoard();
        _cursor = 0;
        UpdateCursor();
        UpdateHeader();
        StartMemorize();  // 开局先亮牌让玩家记忆，倒计时后翻回
    }

    // 记忆阶段：全部翻开，倒计时结束后翻回背面，开始配对
    private void StartMemorize()
    {
        _memorizing = true;
        var pairCount = _total / 2;
        // 配对数越多，记忆时间越长（3~8 秒）
        var secs = Math.Min(8, 2 + pairCount);
        _memorizeTicksLeft = (int)Math.Round(secs * 1000.0 / 33.0);
        for (var i = 0; i < _total; i++)
        {
            _state[i] = 1;   // 临时翻开
            RenderVisual(i);
        }
        SetStatus(Localization.Pick($"记住每张牌的位置！记忆时间 {secs} 秒…", $"Memorize the cards! {secs}s to remember…"));
    }

    private void BuildBoard()
    {
        _board!.Children.Clear();
        _board.RowDefinitions = new RowDefinitions(string.Join(" ", Enumerable.Repeat("*", _rows)));
        _board.ColumnDefinitions = new ColumnDefinitions(string.Join(" ", Enumerable.Repeat("*", _cols)));
        _board.Width = _cols * CardPx + (_cols - 1) * Gap;
        _board.Height = _rows * CardPx + (_rows - 1) * Gap;

        for (var i = 0; i < _total; i++)
        {
            var label = new TextBlock
            {
                FontSize = 22,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _labels[i] = label;

            var card = new Border
            {
                Width = CardPx,
                Height = CardPx,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(0),
                RenderTransform = new TransformGroup
                {
                    Children = { new ScaleTransform(1, 1), new TranslateTransform() }
                },
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                Child = label
            };
            var idx = i;
            card.PointerPressed += (_, _) => OnCardPressed(idx);
            _cards[i] = card;
            Grid.SetRow(card, i / _cols);
            Grid.SetColumn(card, i % _cols);
            _board.Children.Add(card);
            RenderVisual(i);
        }
    }

    // ---------- 交互 ----------
    private void OnCardPressed(int i)
    {
        if (!_started || _busy || _dialogOpen || _memorizing) return;
        if (i >= _total) return;
        if (_state[i] != 0) return;            // 已翻开/已配对：忽略
        if (_revealed.Contains(i)) return;     // 防快速连点同一张

        _revealed.Add(i);
        FlipTo(i, 1, null);
        AudioManager.PlayFlip();

        if (_revealed.Count == 2)
        {
            _totalSteps++;
            UpdateHeader();
            var a = _revealed[0];
            var b = _revealed[1];
            if (_pair[a] == _pair[b])
            {
                _state[a] = 2;
                _state[b] = 2;
                _matchedPairs++;
                _revealed.Clear();
                AudioManager.PlayMatch();
                StartFlash(a);
                StartFlash(b);
                UpdateHeader();
                if (_matchedPairs * 2 == _total)
                    LevelCleared();
            }
            else
            {
                ResolveMismatch(a, b);
            }
        }
    }

    private void ResolveMismatch(int a, int b)
    {
        _busy = true;
        AudioManager.PlayMismatch();
        _shake[a] = ShakeTicks;
        _shake[b] = ShakeTicks;
        _resolveTimer.Interval = TimeSpan.FromMilliseconds(ResolveDelayMs);
        _resolveTimer.Start();
    }

    private void ResolveTimerTick()
    {
        _resolveTimer.Stop();
        FlipTo(_revealed[0], 0, null);
        FlipTo(_revealed[1], 0, () => { _busy = false; });
        _revealed.Clear();
    }

    // ---------- 关卡完成 / 重置 ----------
    private void LevelCleared()
    {
        _totalMs += _levelMs;
        _winFlash = WinFlashTicks;
        if (_flashRect != null) _flashRect.Opacity = 0.55;
        ShowFloat(Localization.Pick($"第 {_level} 关完成！", $"Level {_level} cleared!"));
        AudioManager.PlayWin();

        var s = GameSettings.Load();
        var total = _totalSteps;
        if (s.UpdateBest("memory", total)) s.Save();

        _dialogOpen = true;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = Localization.Pick($"🎉 第 {_level} 关通关！", $"🎉 Level {_level} cleared!"),
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#2E7D32"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = Localization.Pick($"本关用时 {_levelMs / 1000.0:F1}s · 累计 {_totalMs / 1000.0:F1}s · 总步数 {_totalSteps}",
                                     $"This level {_levelMs / 1000.0:F1}s · Total {_totalMs / 1000.0:F1}s · Steps {_totalSteps}"),
            FontSize = 12,
            Foreground = Brush.Parse("#555555"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });
        var next = MakeBtn("继续下一关", () =>
        {
            HideDialog();
            _level++;
            NewLevel();
        });
        next.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(next);
        ShowDialog(panel);
    }

    private void Reshuffle()
    {
        if (!_started || _dialogOpen) return;
        CancelAnims();
        // 仅重排当前关卡的图案位置，不增减数量
        var deck = new List<int>();
        for (var i = 0; i < _total; i++) deck.Add(_pair[i]);
        for (var i = deck.Count - 1; i > 0; i--)
        {
            var j = _rng.Next(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        CancelAnims();
        for (var i = 0; i < _total; i++)
        {
            _pair[i] = deck[i];
            _glyph[i] = Glyphs[deck[i]];
            _color[i] = Brush.Parse(Macaron[deck[i]]);
            _state[i] = 0;
        }
        _matchedPairs = 0;
        _levelMs = 0;
        _revealed.Clear();
        _busy = false;
        for (var i = 0; i < _total; i++) RenderVisual(i);
        _cursor = 0;
        UpdateCursor();
        UpdateHeader();
        StartMemorize();  // 洗牌后也先亮牌记忆
    }

    private void ShowResetDialog()
    {
        if (!_started) return;
        _dialogOpen = true;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = Localization.Pick("确定重新开始？", "Restart the game?"),
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        var ok = MakeBtn("确定", () => { HideDialog(); StartGame(); });
        var cancel = MakeBtn("取消", HideDialog);
        cancel.Background = Brush.Parse("#F0F0F0");
        row.Children.Add(ok);
        row.Children.Add(cancel);
        panel.Children.Add(row);
        ShowDialog(panel);
    }

    private void ShowStartDialog()
    {
        _dialogOpen = true;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = Localization.Pick("记忆翻牌", "Memory Cards"),
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#1565C0"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = Localization.Pick("翻开两张相同图案的牌即可配对，全部配对通关。", "Flip two identical cards to match; clear them all to advance."),
            FontSize = 12,
            Foreground = Brush.Parse("#555555"),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });
        var start = MakeBtn("开始游戏", () =>
        {
            HideDialog();
            _started = true;
            StartGame();
        });
        start.HorizontalAlignment = HorizontalAlignment.Center;
        panel.Children.Add(start);
        ShowDialog(panel);
    }

    // ---------- 弹窗 / 飘字 ----------
    private void ShowDialog(Control content)
    {
        if (_dialog == null || _overlay == null) return;
        _dialog.Child = content;
        _dialog.IsVisible = true;
        _overlay.IsHitTestVisible = true;
    }

    private void HideDialog()
    {
        if (_dialog != null) _dialog.IsVisible = false;
        if (_overlay != null) _overlay.IsHitTestVisible = false;
        _dialogOpen = false;
        UpdateCursor();
    }

    private void ShowFloat(string text)
    {
        if (_floatText == null) return;
        _floatText.Text = text;
        _floatText.IsVisible = true;
        _floatText.Opacity = 1;
        _floatText.RenderTransform = new TranslateTransform(0, 0);
        _floatAge = FloatTicks;
    }

    // ---------- 动画驱动 ----------
    private void Tick()
    {
        _tickCount++;
        var advancing = _started && !_dialogOpen && !_memorizing;
        if (advancing) _levelMs += 33;

        // 记忆阶段倒计时：全部亮牌 → 倒计时结束翻回背面 → 开始配对
        if (_memorizing)
        {
            _memorizeTicksLeft--;
            var secsLeft = Math.Max(0, Math.Ceiling(_memorizeTicksLeft * 33.0 / 1000.0));
            SetStatus(Localization.Pick($"记住每张牌的位置！记忆时间还剩 {secsLeft} 秒…", $"Memorize! {secsLeft}s left…"));
            if (_memorizeTicksLeft <= 0)
            {
                _memorizing = false;
                for (var i = 0; i < _total; i++)
                {
                    _state[i] = 0;
                    RenderVisual(i);
                }
                SetStatus(Localization.Pick("记忆时间到！开始翻牌配对。", "Time's up! Start matching."));
            }
            return;
        }

        // 翻转动画
        for (var i = 0; i < _total; i++)
        {
            if (!_flipActive[i]) continue;
            _flipPhase[i]++;
            var p = _flipPhase[i];
            if (p <= FlipHide)
            {
                SetScale(i, Math.Max(0.02, 1 - p / (double)FlipHide));
            }
            else if (p == FlipHide + 1)
            {
                RenderVisual(i);
                SetScale(i, 0.02);
            }
            else if (p <= FlipHide + FlipShow)
            {
                SetScale(i, Math.Max(0.02, (p - FlipHide) / (double)FlipShow));
            }
            else
            {
                SetScale(i, 1);
                _flipActive[i] = false;
                if (_flashAfter[i]) { _flashAfter[i] = false; StartFlash(i); }
                var d = _flipDone[i]; _flipDone[i] = null; d?.Invoke();
            }
        }

        // 配对成功高光
        for (var i = 0; i < _total; i++)
        {
            if (_flash[i] <= 0) continue;
            _flash[i]--;
            var pulse = 1 + 0.12 * Math.Sin((FlashTicks - _flash[i]) / 2.0);
            SetScale(i, pulse);
            SetBorder(i, true);
            if (_flash[i] == 0) { SetScale(i, 1); SetBorder(i, false); }
        }

        // 失败抖动
        for (var i = 0; i < _total; i++)
        {
            if (_shake[i] <= 0) continue;
            _shake[i]--;
            SetTranslate(i, _shake[i] % 2 == 0 ? 4 : -4);
            if (_shake[i] == 0) SetTranslate(i, 0);
        }

        // 通关白闪
        if (_winFlash > 0)
        {
            _winFlash--;
            if (_flashRect != null) _flashRect.Opacity = 0.55 * (_winFlash / (double)WinFlashTicks);
        }

        // 飘字
        if (_floatAge > 0)
        {
            _floatAge--;
            if (_floatText != null)
            {
                _floatText.Opacity = _floatAge / (double)FloatTicks;
                _floatText.RenderTransform = new TranslateTransform(0, -(FloatTicks - _floatAge) * 0.8);
                if (_floatAge == 0) _floatText.IsVisible = false;
            }
        }

        if (_tickCount % 6 == 0) UpdateTime();
    }

    private void FlipTo(int i, int target, Action? onDone)
    {
        _state[i] = target;
        _flipActive[i] = true;
        _flipPhase[i] = 0;
        _flipDone[i] = onDone;
    }

    private void StartFlash(int i)
    {
        if (_flipActive[i]) { _flashAfter[i] = true; return; }
        _flash[i] = FlashTicks;
    }

    private void CancelAnims()
    {
        _resolveTimer.Stop();
        for (var i = 0; i < _total; i++)
        {
            _flipActive[i] = false;
            _flashAfter[i] = false;
            _flash[i] = 0;
            _shake[i] = 0;
            SetScale(i, 1);
            SetTranslate(i, 0);
        }
        _busy = false;
        _winFlash = 0;
        _floatAge = 0;
        if (_flashRect != null) _flashRect.Opacity = 0;
        if (_floatText != null) _floatText.IsVisible = false;
    }

    // ---------- 渲染辅助 ----------
    private void RenderVisual(int i)
    {
        var border = _cards[i];
        var label = _labels[i];
        if (_state[i] == 0)
        {
            // 背面：统一图案（圆角 + 简易斜纹感）
            border.Background = Brush.Parse("#5C6BC0");
            label.Text = "🂠";
            label.Foreground = Brush.Parse("#C5CAE9");
        }
        else
        {
            border.Background = _color[i];
            label.Text = _glyph[i];
            label.Foreground = Brushes.White;
        }
        SetBorder(i, false);
    }

    private void SetBorder(int i, bool flashGreen)
    {
        if (flashGreen)
        {
            _cards[i].BorderBrush = Brush.Parse("#2ECC71");
            _cards[i].BorderThickness = new Thickness(3);
            return;
        }
        if (i == _cursor && _started && !_dialogOpen)
        {
            _cards[i].BorderBrush = Brush.Parse("#FFB703");
            _cards[i].BorderThickness = new Thickness(3);
        }
        else
        {
            _cards[i].BorderBrush = Brushes.Transparent;
            _cards[i].BorderThickness = new Thickness(0);
        }
    }

    private void UpdateCursor()
    {
        for (var i = 0; i < _total; i++)
            if (_state[i] == 0) SetBorder(i, false);
        if (_cursor < _total) SetBorder(_cursor, false);
    }

    private void SetScale(int i, double s)
    {
        if (_cards[i].RenderTransform is TransformGroup tg && tg.Children[0] is ScaleTransform st)
        {
            st.ScaleX = s;
            st.ScaleY = s;
        }
    }

    private void SetTranslate(int i, double x)
    {
        if (_cards[i].RenderTransform is TransformGroup tg && tg.Children[1] is TranslateTransform tt)
            tt.X = x;
    }

    // ---------- 键盘 ----------
    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (!_started || _dialogOpen || _memorizing) return;
        var k = GameIsland.Helpers.KeyDirection.ToDirectionKey(e.Key);
        var col = _cursor % _cols;
        var row = _cursor / _cols;
        switch (k)
        {
            case Key.Left:
                if (col > 0) { _cursor--; UpdateCursor(); }
                break;
            case Key.Right:
                if (col < _cols - 1) { _cursor++; UpdateCursor(); }
                break;
            case Key.Up:
                if (row > 0) { _cursor -= _cols; UpdateCursor(); }
                break;
            case Key.Down:
                if (row < _rows - 1) { _cursor += _cols; UpdateCursor(); }
                break;
            case Key.Space or Key.Enter:
                OnCardPressed(_cursor);
                break;
        }
    }

    // ---------- 文本 ----------
    private void UpdateHeader()
    {
        if (_levelText != null) _levelText.Text = Localization.Pick($"关卡 {_level}", $"Level {_level}");
        if (_stepsText != null) _stepsText.Text = Localization.Pick($"步数 {_totalSteps}", $"Steps {_totalSteps}");
        if (_pairsText != null) _pairsText.Text = Localization.Pick($"配对 {_matchedPairs}/{_total / 2}", $"Pairs {_matchedPairs}/{_total / 2}");
    }

    private void UpdateTime()
    {
        if (_timeText != null)
            _timeText.Text = Localization.Pick($"用时 {_levelMs / 1000.0:F1}s", $"Time {_levelMs / 1000.0:F1}s");
    }

    private void SetStatus(string t)
    {
        if (_statusText != null) _statusText.Text = t;
    }
}
