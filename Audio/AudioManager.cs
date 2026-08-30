using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Threading;
using GameIsland.Models;

namespace GameIsland.Audio;

internal static class AudioManager
{
    private const string Alias = "giBgm";
    private const int MciBufferSize = 128;

    [DllImport("winmm.dll")]
    private static extern int mciSendString(string command, StringBuilder? buffer, int bufferSize, IntPtr hwndCallback);

    [DllImport("winmm.dll", CharSet = CharSet.Auto)]
    private static extern bool PlaySound(string? pszSound, IntPtr hmod, int fdwSound);
    private const int SND_ASYNC = 0x0001;
    private const int SND_FILENAME = 0x00020000;
    private const int SND_NODEFAULT = 0x0002;

    private static bool _playing;
    private static bool _loopSingle;
    private static int _volume = 700; // 0-1000
    private static string[] _playlist = Array.Empty<string>();
    private static int _index;
    private static DispatcherTimer? _advTimer;

    private static string BuiltinWav => Path.Combine(GameSettings.DataDirectory, "builtin_bgm.wav");

    public static bool IsPlaying => _playing;
    // 声音总开关：音乐与音效统一由内存中的 _soundOn 控制（合并后的单一开关）。
    // 不每次从磁盘读，避免 Show()/ShowGame() 无条件 Start() 与磁盘读写的时序导致开关失效。
    private static bool _soundOn = true;

    static AudioManager()
    {
        try { _soundOn = GameSettings.Load().MusicEnabled; }
        catch { _soundOn = true; }
    }

    public static bool IsSoundEnabled => _soundOn;
    public static bool IsMusicEnabled => _soundOn;
    public static bool IsSfxEnabled => _soundOn;

    // 统一的音效播放入口：仅在"声音"总开关开启时播放
    private static void PlayWav(string file)
    {
        if (!IsSoundEnabled) return;
        try
        {
            PlaySound(file, IntPtr.Zero, SND_ASYNC | SND_FILENAME | SND_NODEFAULT);
        }
        catch (Exception)
        {
        }
    }

    private static string TapWav => Path.Combine(GameSettings.DataDirectory, "wooden_tap.wav");
    private static string ImpactWav => Path.Combine(GameSettings.DataDirectory, "bowling_impact.wav");
    private static string BrickWav => Path.Combine(GameSettings.DataDirectory, "breakout_brick.wav");
    private static string DropWav => Path.Combine(GameSettings.DataDirectory, "breakout_drop.wav");
    private static string LaunchWav => Path.Combine(GameSettings.DataDirectory, "bubble_launch.wav");
    private static string PopWav => Path.Combine(GameSettings.DataDirectory, "bubble_pop.wav");
    private static string ClickWav => Path.Combine(GameSettings.DataDirectory, "color_click.wav");
    private static string WinWav => Path.Combine(GameSettings.DataDirectory, "color_win.wav");
    private static string CorrectWav => Path.Combine(GameSettings.DataDirectory, "tf_correct.wav");
    private static string StepWav => Path.Combine(GameSettings.DataDirectory, "maze_step.wav");
    private static string BumpWav => Path.Combine(GameSettings.DataDirectory, "maze_bump.wav");
    private static string FlipWav => Path.Combine(GameSettings.DataDirectory, "card_flip.wav");
    private static string MatchWav => Path.Combine(GameSettings.DataDirectory, "card_match.wav");
    private static string MismatchWav => Path.Combine(GameSettings.DataDirectory, "card_mismatch.wav");
    private static string ReversiPlaceWav => Path.Combine(GameSettings.DataDirectory, "reversi_place.wav");
    private static string ReversiFlipWav => Path.Combine(GameSettings.DataDirectory, "reversi_flip.wav");
    private static string ReversiEndWav => Path.Combine(GameSettings.DataDirectory, "reversi_end.wav");
    private static string CardClickWav => Path.Combine(GameSettings.DataDirectory, "card_click.wav");
    private static string PageSwitchWav => Path.Combine(GameSettings.DataDirectory, "page_switch.wav");
    private static string ChargeWav => Path.Combine(GameSettings.DataDirectory, "basket_charge.wav");
    private static string BasketScoreWav => Path.Combine(GameSettings.DataDirectory, "basket_score.wav");
    private static string BasketOverWav => Path.Combine(GameSettings.DataDirectory, "basket_over.wav");
    private static string FlapWav => Path.Combine(GameSettings.DataDirectory, "gen_flap.wav");
    private static string ScoreWav => Path.Combine(GameSettings.DataDirectory, "gen_score.wav");
    private static string GameOverWav => Path.Combine(GameSettings.DataDirectory, "gen_gameover.wav");
    private static string HitWav => Path.Combine(GameSettings.DataDirectory, "gen_hit.wav");
    private static string MoveWav => Path.Combine(GameSettings.DataDirectory, "gen_move.wav");

    // 木鱼敲击音效：异步播放，独立于 BGM，不阻塞界面
    public static void PlayTap()
    {
        try
        {
            var file = TapWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteTap(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 保龄球撞击音效：异步播放，独立于 BGM，不阻塞界面
    public static void PlayImpact()
    {
        try
        {
            var file = ImpactWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteImpact(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 打砖块撞击砖块音效：清脆"叮"，异步播放
    public static void PlayBrick()
    {
        try
        {
            var file = BrickWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteBrick(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 打砖块掉球失败音效：下行失落音，异步播放
    public static void PlayDrop()
    {
        try
        {
            var file = DropWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteDrop(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 泡泡龙发射音效：轻快上行，异步播放
    public static void PlayLaunch()
    {
        try
        {
            var file = LaunchWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteLaunch(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 泡泡龙消除音效：明亮"啵"，异步播放
    public static void PlayPop()
    {
        try
        {
            var file = PopWav;
            if (!File.Exists(file)) ChiptuneGenerator.WritePop(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 色块点击音效：柔和短促"嗒"，异步播放
    public static void PlayClick()
    {
        try
        {
            var file = ClickWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteClick(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 通关音效：上行琶音，异步播放
    public static void PlayWin()
    {
        try
        {
            var file = WinWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteWin(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 答对/通关音效：明亮双音铃音，异步播放
    public static void PlayCorrect()
    {
        try
        {
            var file = CorrectWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteCorrect(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 迷宫脚步声：极短轻点，异步播放
    public static void PlayStep()
    {
        try
        {
            var file = StepWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteStep(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 迷宫撞墙声：低沉短促"咔"，异步播放
    public static void PlayBump()
    {
        try
        {
            var file = BumpWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteBump(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 翻牌音效：轻快"呋"滑音，异步播放
    public static void PlayFlip()
    {
        try
        {
            var file = FlipWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteFlip(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 配对成功音效：明亮上行双音，异步播放
    public static void PlayMatch()
    {
        try
        {
            var file = MatchWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteMatch(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 配对失败音效：柔和低沉下行，异步播放
    public static void PlayMismatch()
    {
        try
        {
            var file = MismatchWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteMismatch(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 黑白棋落子音效：短促"嗒"，异步播放
    public static void PlayReversiPlace()
    {
        try
        {
            var file = ReversiPlaceWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteReversiPlace(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 黑白棋翻子音效：明亮上滑"啵"，异步播放
    public static void PlayReversiFlip()
    {
        try
        {
            var file = ReversiFlipWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteReversiFlip(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 黑白棋结束音效：柔和双音下行，异步播放
    public static void PlayReversiEnd()
    {
        try
        {
            var file = ReversiEndWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteReversiEnd(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 卡片点击音效：清脆短促"叮"，异步播放
    public static void PlayCardClick()
    {
        try
        {
            var file = CardClickWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteCardClick(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 页面切换音效：柔和上滑"咻"，异步播放
    public static void PlayPageSwitch()
    {
        try
        {
            var file = PageSwitchWav;
            if (!File.Exists(file)) ChiptuneGenerator.WritePageSwitch(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 投篮蓄力音效：上行滑音，异步播放
    public static void PlayCharge()
    {
        try
        {
            var file = ChargeWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteCharge(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 投篮进球音效：明亮双音，异步播放
    public static void PlayBasketScore()
    {
        try
        {
            var file = BasketScoreWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteBasketScore(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 投篮游戏结束音效：下行三音，异步播放
    public static void PlayBasketOver()
    {
        try
        {
            var file = BasketOverWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteBasketOver(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 通用·拍翅/跳跃声
    public static void PlayFlap()
    {
        try
        {
            var file = FlapWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteFlap(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 通用·得分/吃食声
    public static void PlayScore()
    {
        try
        {
            var file = ScoreWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteScore(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 通用·游戏结束声
    public static void PlayGameOver()
    {
        try
        {
            var file = GameOverWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteGameOver(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 通用·碰撞/撞击声
    public static void PlayHit()
    {
        try
        {
            var file = HitWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteHit(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    // 通用·移动/轻点声
    public static void PlayMove()
    {
        try
        {
            var file = MoveWav;
            if (!File.Exists(file)) ChiptuneGenerator.WriteMove(file);
            PlayWav(file);
        }
        catch (Exception)
        {
        }
    }

    public static void Start()
    {
        if (_playing) return;
        var settings = GameSettings.Load();
        if (!IsMusicEnabled) return;

        try
        {
            EnsureBuiltin();
            var custom = LoadCustom();
            _playlist = custom.Length > 0 ? custom : new[] { BuiltinWav };
            _index = 0;
            _loopSingle = _playlist.Length == 1;
            SetVolume(settings.MusicVolume);
            PlayCurrent(_loopSingle);
            _playing = true;
            if (!_loopSingle) StartTimer();
        }
        catch (Exception)
        {
            _playing = false;
        }
    }

    public static void Stop()
    {
        try
        {
            StopMci();
            StopTimer();
        }
        catch (Exception)
        {
        }
        _playing = false;
    }

    public static void SetVolume(int percent)
    {
        _volume = Math.Clamp(percent, 0, 100) * 10; // 0-1000
        try
        {
            mciSendString($"setaudio {Alias} volume to {_volume}", null, 0, IntPtr.Zero);
        }
        catch (Exception)
        {
        }
    }

    // 声音总开关：一次切换同时控制背景音乐与所有音效
    public static void ToggleSound()
    {
        var on = !_soundOn;          // 基于内存标志翻转，立即生效
        _soundOn = on;
        var settings = GameSettings.Load();
        settings.MusicEnabled = on;
        settings.SfxEnabled = on;   // 保持两字段同步，兼容旧存档
        settings.Save();
        if (on) Start();
        else Stop();
    }

    // 直接设置声音总开关（供设置页复选框调用）
    public static void SetSound(bool on)
    {
        _soundOn = on;              // 立即更新内存标志，保证后续播放/Start 立刻生效
        var settings = GameSettings.Load();
        settings.MusicEnabled = on;
        settings.SfxEnabled = on;
        settings.Save();
        if (on) Start();
        else Stop();
    }

    private static void EnsureBuiltin()
    {
        if (!File.Exists(BuiltinWav))
            ChiptuneGenerator.WriteBuiltin(BuiltinWav);
    }

    private static string[] LoadCustom()
    {
        var dir = GameSettings.MusicDirectory;
        if (!Directory.Exists(dir)) return Array.Empty<string>();
        var files = Directory.GetFiles(dir);
        var list = new System.Collections.Generic.List<string>();
        foreach (var f in files)
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext is ".mp3" or ".wav")
                list.Add(f);
        }
        return list.ToArray();
    }

    private static void PlayCurrent(bool loop)
    {
        StopMci();
        if (_playlist.Length == 0) return;
        var file = _playlist[_index % _playlist.Length];
        var type = Path.GetExtension(file).Equals(".mp3", StringComparison.OrdinalIgnoreCase) ? "mpegvideo" : "waveaudio";
        mciSendString($"open \"{file}\" type {type} alias {Alias}", null, 0, IntPtr.Zero);
        mciSendString(loop ? $"play {Alias} repeat" : $"play {Alias}", null, 0, IntPtr.Zero);
        mciSendString($"setaudio {Alias} volume to {_volume}", null, 0, IntPtr.Zero);
    }

    private static void StopMci()
    {
        mciSendString($"stop {Alias}", null, 0, IntPtr.Zero);
        mciSendString($"close {Alias}", null, 0, IntPtr.Zero);
    }

    private static void StartTimer()
    {
        StopTimer();
        _advTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _advTimer.Tick += OnTick;
        _advTimer.Start();
    }

    private static void StopTimer()
    {
        if (_advTimer != null)
        {
            _advTimer.Stop();
            _advTimer.Tick -= OnTick;
            _advTimer = null;
        }
    }

    private static void OnTick(object? sender, EventArgs e)
    {
        if (!_playing || _loopSingle) return;
        var sb = new StringBuilder(MciBufferSize);
        mciSendString($"status {Alias} mode", sb, MciBufferSize, IntPtr.Zero);
        if (sb.ToString().Trim().Equals("stopped", StringComparison.OrdinalIgnoreCase))
        {
            _index++;
            PlayCurrent(false);
        }
    }
}
