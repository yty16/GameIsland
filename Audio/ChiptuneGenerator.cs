using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GameIsland.Audio;

internal static class ChiptuneGenerator
{
    private const int SampleRate = 22050;
    private const int Bpm = 125;
    private static readonly Random _trng = new();

    private static readonly Dictionary<string, double> Notes = new()
    {
        ["C3"] = 130.81, ["D3"] = 146.83, ["E3"] = 164.81, ["F3"] = 174.61,
        ["G3"] = 196.00, ["A3"] = 220.00, ["B3"] = 246.94,
        ["C4"] = 261.63, ["D4"] = 293.66, ["E4"] = 329.63, ["F4"] = 349.23,
        ["G4"] = 392.00, ["A4"] = 440.00, ["B4"] = 493.88,
        ["C5"] = 523.25, ["D5"] = 587.33, ["E5"] = 659.25, ["F5"] = 698.46,
        ["G5"] = 783.99, ["A5"] = 880.00
    };

    // 16 拍旋律（C 大调，循环首尾落在主音，无缝循环）
    private static readonly (string note, double beats)[] Melody =
    {
        ("C5", 1), ("E5", 1), ("G5", 1), ("E5", 1),
        ("C5", 1), ("D5", 1), ("E5", 1), ("G5", 1),
        ("A5", 2), ("G5", 1), ("E5", 1), ("C5", 1), ("D5", 1), ("E5", 2)
    };

    // 4 小节低音（每小节 4 拍的和弦根音）
    private static readonly (string note, double beats)[] Bass =
    {
        ("C3", 4), ("G3", 4), ("A3", 4), ("F3", 4)
    };

    public static void WriteBuiltin(string path)
    {
        var beat = 60.0 / Bpm;
        var totalBeats = 16.0;
        var total = (int)(totalBeats * beat * SampleRate);
        var buf = new float[total];

        RenderVoice(buf, beat, Melody, 0.26, SampleRate);
        RenderVoice(buf, beat, Bass, 0.16, SampleRate);

        for (var i = 0; i < buf.Length; i++)
            buf[i] = Math.Max(-1f, Math.Min(1f, buf[i]));

        WriteWav(path, buf, SampleRate);
    }

    // 木鱼敲击"笃"声：短促木质闷响，含基频 + 低频厚度 + 瞬态噪声，快速衰减
    public static void WriteTap(string path)
    {
        var sr = SampleRate;
        var dur = 0.14;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 430 * t) * 0.85 + Math.Sin(2 * Math.PI * 175 * t) * 0.45;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.3 * Math.Exp(-t * 110);
            var decay = Math.Exp(-t * 36);
            buf[i] = (float)((body * decay + noise) * 0.55);
        }
        WriteWav(path, buf, sr);
    }

    // 保龄球撞击声：中低频"咚"加木质泛音与瞬态噪声，短促有厚度
    public static void WriteImpact(string path)
    {
        var sr = SampleRate;
        var dur = 0.185;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 300 * t) * 0.7 + Math.Sin(2 * Math.PI * 120 * t) * 0.55;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.5 * Math.Exp(-t * 60);
            var decay = Math.Exp(-t * 24);
            buf[i] = (float)((body * decay + noise) * 0.62);
        }
        WriteWav(path, buf, sr);
    }

    // 砖块撞击声：清脆"叮"声，高频基音 + 泛音 + 极短瞬态，快速衰减
    public static void WriteBrick(string path)
    {
        var sr = SampleRate;
        var dur = 0.09;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 880 * t) * 0.6
                       + Math.Sin(2 * Math.PI * 1320 * t) * 0.3
                       + Math.Sin(2 * Math.PI * 1760 * t) * 0.15;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.18 * Math.Exp(-t * 200);
            var decay = Math.Exp(-t * 70);
            buf[i] = (float)((body * decay + noise) * 0.5);
        }
        WriteWav(path, buf, sr);
    }

    // 掉球失败声：下行"哔—"音，频率从 520 滑到 110，带轻微颤动，失落感
    public static void WriteDrop(string path)
    {
        var sr = SampleRate;
        var dur = 0.4;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var phase = t / dur;
            var freq = 520 - 410 * phase;            // 520→110 线性下滑
            var wob = 1 + 0.02 * Math.Sin(2 * Math.PI * 18 * t);
            var tone = Math.Sin(2 * Math.PI * freq * wob * t);
            var decay = Math.Exp(-t * 5.5);
            buf[i] = (float)(tone * decay * 0.45);
        }
        WriteWav(path, buf, sr);
    }

    // 泡泡发射声：轻快上行"咻"，频率 320→760 滑音，柔和
    public static void WriteLaunch(string path)
    {
        var sr = SampleRate;
        var dur = 0.12;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var phase = t / dur;
            var freq = 320 + 440 * phase;            // 320→760 上行
            var tone = Math.Sin(2 * Math.PI * freq * t);
            var decay = Math.Exp(-t * 8);
            buf[i] = (float)(tone * decay * 0.32);
        }
        WriteWav(path, buf, sr);
    }

    // 泡泡消除声：明亮"啵"，基频 740 速降 + 泛音，短促清脆
    public static void WritePop(string path)
    {
        var sr = SampleRate;
        var dur = 0.11;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * (740 - 240 * (t / dur)) * t) * 0.6
                       + Math.Sin(2 * Math.PI * (1480 - 480 * (t / dur)) * t) * 0.25;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.12 * Math.Exp(-t * 220);
            var decay = Math.Exp(-t * 55);
            buf[i] = (float)((body * decay + noise) * 0.5);
        }
        WriteWav(path, buf, sr);
    }


    // 色块点击声：柔和短促"嗒"，中频正弦 + 极短瞬态，快速衰减
    public static void WriteClick(string path)
    {
        var sr = SampleRate;
        var dur = 0.06;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 660 * t) * 0.5
                       + Math.Sin(2 * Math.PI * 990 * t) * 0.2;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.1 * Math.Exp(-t * 260);
            var decay = Math.Exp(-t * 90);
            buf[i] = (float)((body * decay + noise) * 0.45);
        }
        WriteWav(path, buf, sr);
    }

    // 通关声：C5-E5-G5 上行三连音琶音，明亮欢快
    public static void WriteWin(string path)
    {
        var sr = SampleRate;
        var dur = 0.42;
        var len = (int)(dur * sr);
        var buf = new float[len];
        double[] freqs = { 523.25, 659.25, 783.99, 1046.50 };
        var seg = dur / freqs.Length;
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var idx = Math.Min((int)(t / seg), freqs.Length - 1);
            var lt = t - idx * seg;
            var tone = Math.Sin(2 * Math.PI * freqs[idx] * t)
                       + 0.3 * Math.Sin(2 * Math.PI * freqs[idx] * 2 * t);
            var env = Math.Min(1.0, lt / 0.01) * Math.Exp(-lt * 6);
            buf[i] = (float)(tone * env * 0.32);
        }
        WriteWav(path, buf, sr);
    }


    // 答对/通关：明亮双音"叮—咚"铃音，高频正弦 + 泛音 + 快速衰减
    public static void WriteCorrect(string path)
    {
        var sr = SampleRate;
        var dur = 0.3;
        var len = (int)(dur * sr);
        var buf = new float[len];
        double[] freqs = { 783.99, 1046.50 }; // G5, C6
        var seg = dur / freqs.Length;
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var idx = Math.Min((int)(t / seg), freqs.Length - 1);
            var lt = t - idx * seg;
            var tone = Math.Sin(2 * Math.PI * freqs[idx] * t)
                       + 0.35 * Math.Sin(2 * Math.PI * freqs[idx] * 2 * t);
            var env = Math.Min(1.0, lt / 0.008) * Math.Exp(-lt * 9);
            buf[i] = (float)(tone * env * 0.34);
        }
        WriteWav(path, buf, sr);
    }

    // 脚步声：极短柔和的木质轻点，含瞬态噪声，快速衰减
    public static void WriteStep(string path)
    {
        var sr = SampleRate;
        var dur = 0.05;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 320 * t) * 0.4 + Math.Sin(2 * Math.PI * 150 * t) * 0.3;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.12 * Math.Exp(-t * 240);
            var decay = Math.Exp(-t * 120);
            buf[i] = (float)((body * decay + noise) * 0.4);
        }
        WriteWav(path, buf, sr);
    }

    // 撞墙声：低沉短促的木质"咔"，带低频厚度
    public static void WriteBump(string path)
    {
        var sr = SampleRate;
        var dur = 0.1;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 180 * t) * 0.7 + Math.Sin(2 * Math.PI * 90 * t) * 0.5;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.18 * Math.Exp(-t * 200);
            var decay = Math.Exp(-t * 55);
            buf[i] = (float)((body * decay + noise) * 0.5);
        }
        WriteWav(path, buf, sr);
    }

    // 翻牌声：轻快"呋"的短促滑音，600→300 频率微降 + 极短噪声，柔和
    public static void WriteFlip(string path)
    {
        var sr = SampleRate;
        var dur = 0.08;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var phase = t / dur;
            var freq = 600 - 300 * phase;            // 600→300 下行
            var tone = Math.Sin(2 * Math.PI * freq * t);
            var noise = (_trng.NextDouble() * 2 - 1) * 0.08 * Math.Exp(-t * 200);
            var decay = Math.Exp(-t * 50);
            buf[i] = (float)((tone * 0.35 + noise) * decay * 0.4);
        }
        WriteWav(path, buf, sr);
    }

    // 配对成功声：明亮上行双音"叮—咚"(E5→A5)，欢快清脆
    public static void WriteMatch(string path)
    {
        var sr = SampleRate;
        var dur = 0.22;
        var len = (int)(dur * sr);
        var buf = new float[len];
        double[] freqs = { 659.25, 880.00 }; // E5, A5
        var seg = dur / freqs.Length;
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var idx = Math.Min((int)(t / seg), freqs.Length - 1);
            var lt = t - idx * seg;
            var tone = Math.Sin(2 * Math.PI * freqs[idx] * t)
                       + 0.3 * Math.Sin(2 * Math.PI * freqs[idx] * 2 * t);
            var env = Math.Min(1.0, lt / 0.006) * Math.Exp(-lt * 10);
            buf[i] = (float)(tone * env * 0.32);
        }
        WriteWav(path, buf, sr);
    }

    // 配对失败声：柔和低沉下行"布—"(320→170)，短促不刺耳
    public static void WriteMismatch(string path)
    {
        var sr = SampleRate;
        var dur = 0.16;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var phase = t / dur;
            var freq = 320 - 150 * phase;            // 320→170 下行
            var tone = Math.Sin(2 * Math.PI * freq * t) + 0.2 * Math.Sin(2 * Math.PI * freq * 2 * t);
            var decay = Math.Exp(-t * 18);
            buf[i] = (float)(tone * decay * 0.3);
        }
        WriteWav(path, buf, sr);
    }

    // 黑白棋落子声：短促木质"嗒"，含基频 + 低频厚度 + 瞬态噪声
    public static void WriteReversiPlace(string path)
    {
        var sr = SampleRate;
        var dur = 0.12;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 470 * t) * 0.7 + Math.Sin(2 * Math.PI * 180 * t) * 0.4;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.35 * Math.Exp(-t * 90);
            var decay = Math.Exp(-t * 30);
            buf[i] = (float)((body + noise) * decay * 0.5);
        }
        WriteWav(path, buf, sr);
    }

    // 黑白棋翻子声：明亮上滑短"啵"
    public static void WriteReversiFlip(string path)
    {
        var sr = SampleRate;
        var dur = 0.1;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var freq = 280 + 340 * (t / dur);   // 280→620 线性上滑
            buf[i] = (float)(Math.Sin(2 * Math.PI * freq * t) * Math.Exp(-t * 16) * 0.4);
        }
        WriteWav(path, buf, sr);
    }

    // 黑白棋结束声：柔和双音下行"咚—咚"
    public static void WriteReversiEnd(string path)
    {
        var sr = SampleRate;
        var dur = 0.55;
        var len = (int)(dur * sr);
        var buf = new float[len];
        double[] fr = { 392, 262 };   // G4 → C4 下行
        var nb = dur / 2;
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var k = (int)(t / nb);
            if (k > 1) k = 1;
            var lt = t - k * nb;
            var env = Math.Sin(Math.PI * Math.Min(lt / nb, 1));   // 柔和起落包络
            buf[i] = (float)(Math.Sin(2 * Math.PI * fr[k] * lt) * env * 0.32);
        }
        WriteWav(path, buf, sr);
    }

    // 卡片点击声：清脆短促"叮"，上行小三度，带快速衰减
    public static void WriteCardClick(string path)
    {
        var sr = SampleRate;
        var dur = 0.07;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 720 * t) * 0.8 + Math.Sin(2 * Math.PI * 1080 * t) * 0.35;
            var decay = Math.Exp(-t * 60);
            buf[i] = (float)(body * decay * 0.45);
        }
        WriteWav(path, buf, sr);
    }

    // 页面切换声：柔和上滑"咻"，频率从 300 滑到 760，带轻微尾音
    public static void WritePageSwitch(string path)
    {
        var sr = SampleRate;
        var dur = 0.16;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var freq = 300 + 460 * (t / dur);
            var body = Math.Sin(2 * Math.PI * freq * t) * 0.7;
            var decay = Math.Exp(-t * 9);
            buf[i] = (float)(body * decay * 0.4);
        }
        WriteWav(path, buf, sr);
    }

    // 投篮蓄力声：上行"咻—"滑音（220→740Hz），像拉弓蓄力，柔和渐弱
    public static void WriteCharge(string path)
    {
        var sr = SampleRate;
        var dur = 0.26;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var phase = t / dur;
            var freq = 220 + 520 * phase;            // 220→740 上行
            var tone = Math.Sin(2 * Math.PI * freq * t);
            var env = Math.Min(1.0, t / 0.02) * Math.Exp(-t * 1.6);
            buf[i] = (float)(tone * env * 0.3);
        }
        WriteWav(path, buf, sr);
    }

    // 投篮进球声：明亮上行双音"叮—咚"（E5→B5），清脆带泛音，落袋喜悦感
    public static void WriteBasketScore(string path)
    {
        var sr = SampleRate;
        var dur = 0.32;
        var len = (int)(dur * sr);
        var buf = new float[len];
        double[] freqs = { 659.25, 987.77 };        // E5, B5
        var seg = dur / freqs.Length;
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var idx = Math.Min((int)(t / seg), freqs.Length - 1);
            var lt = t - idx * seg;
            var tone = Math.Sin(2 * Math.PI * freqs[idx] * t)
                       + 0.3 * Math.Sin(2 * Math.PI * freqs[idx] * 2 * t);
            var env = Math.Min(1.0, lt / 0.006) * Math.Exp(-lt * 8);
            buf[i] = (float)(tone * env * 0.34);
        }
        WriteWav(path, buf, sr);
    }

    // 游戏结束声：下行三音（C5→G#4→E4），柔和渐弱，收束感
    public static void WriteBasketOver(string path)
    {
        var sr = SampleRate;
        var dur = 0.55;
        var len = (int)(dur * sr);
        var buf = new float[len];
        double[] freqs = { 523.25, 415.30, 329.63 };  // C5, G#4, E4
        var seg = dur / freqs.Length;
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var idx = Math.Min((int)(t / seg), freqs.Length - 1);
            var lt = t - idx * seg;
            var tone = Math.Sin(2 * Math.PI * freqs[idx] * t)
                       + 0.25 * Math.Sin(2 * Math.PI * freqs[idx] * 2 * t);
            var env = Math.Min(1.0, lt / 0.01) * Math.Exp(-lt * 5);
            buf[i] = (float)(tone * env * 0.32);
        }
        WriteWav(path, buf, sr);
    }

    // 通用·拍翅/跳跃声：短促上行"噗"，频率 360→560 滑音，柔和
    public static void WriteFlap(string path)
    {
        var sr = SampleRate;
        var dur = 0.09;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var freq = 360 + 200 * (t / dur);
            var tone = Math.Sin(2 * Math.PI * freq * t) * 0.6 + Math.Sin(2 * Math.PI * freq * 2 * t) * 0.18;
            var decay = Math.Exp(-t * 38);
            buf[i] = (float)(tone * decay * 0.4);
        }
        WriteWav(path, buf, sr);
    }

    // 通用·得分/吃食声：明亮双音 C5→E5 上行"叮"，快速衰减
    public static void WriteScore(string path)
    {
        var sr = SampleRate;
        var dur = 0.13;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var freq = 523 + 136 * (t / dur); // C5 523 → E5 659
            var body = Math.Sin(2 * Math.PI * freq * t) * 0.55 + Math.Sin(2 * Math.PI * freq * 1.5 * t) * 0.22;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.1 * Math.Exp(-t * 240);
            var decay = Math.Exp(-t * 26);
            buf[i] = (float)((body * decay + noise) * 0.46);
        }
        WriteWav(path, buf, sr);
    }

    // 通用·游戏结束声：下行失落音，频率 460→150 滑落，带轻微颤动
    public static void WriteGameOver(string path)
    {
        var sr = SampleRate;
        var dur = 0.5;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var phase = t / dur;
            var freq = 460 - 310 * phase;
            var wob = 1 + 0.02 * Math.Sin(2 * Math.PI * 15 * t);
            var tone = Math.Sin(2 * Math.PI * freq * wob * t);
            var decay = Math.Exp(-t * 4.5);
            buf[i] = (float)(tone * decay * 0.46);
        }
        WriteWav(path, buf, sr);
    }

    // 通用·碰撞/撞击声：低频"咚" + 短促噪声爆，短厚
    public static void WriteHit(string path)
    {
        var sr = SampleRate;
        var dur = 0.16;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var body = Math.Sin(2 * Math.PI * 200 * t) * 0.6 + Math.Sin(2 * Math.PI * 90 * t) * 0.5;
            var noise = (_trng.NextDouble() * 2 - 1) * 0.55 * Math.Exp(-t * 55);
            var decay = Math.Exp(-t * 22);
            buf[i] = (float)((body * decay + noise) * 0.6);
        }
        WriteWav(path, buf, sr);
    }

    // 通用·移动/轻点：极短高频"嗒"，快速衰减
    public static void WriteMove(string path)
    {
        var sr = SampleRate;
        var dur = 0.04;
        var len = (int)(dur * sr);
        var buf = new float[len];
        for (var i = 0; i < len; i++)
        {
            var t = i / (double)sr;
            var tone = Math.Sin(2 * Math.PI * 620 * t) * 0.5 + Math.Sin(2 * Math.PI * 930 * t) * 0.18;
            var decay = Math.Exp(-t * 110);
            buf[i] = (float)(tone * decay * 0.4);
        }
        WriteWav(path, buf, sr);
    }

    private static void RenderVoice(float[] buf, double beat, (string note, double beats)[] seq, double amp, int sr)
    {
        var t = 0.0;
        foreach (var (note, beats) in seq)
        {
            if (!Notes.TryGetValue(note, out var freq))
            {
                t += beats * beat;
                continue;
            }
            var start = (int)(t * sr);
            var len = (int)(beats * beat * sr);
            var attack = (int)(0.008 * sr);
            var release = (int)(0.05 * sr);
            for (var i = 0; i < len; i++)
            {
                var idx = start + i;
                if (idx >= buf.Length) break;
                var env = 1.0;
                if (i < attack) env = i / (double)attack;
                else if (i > len - release) env = Math.Max(0.0, (len - i) / (double)release);
                buf[idx] += (float)(Math.Sin(2 * Math.PI * freq * (i / (double)sr)) * env * amp);
            }
            t += beats * beat;
        }
    }

    private static void WriteWav(string path, float[] samples, int sr)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);
        var dataLen = samples.Length * 2;
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataLen);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sr);
        bw.Write(sr * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataLen);
        foreach (var s in samples)
        {
            var v = (short)(s * 32767);
            bw.Write(v);
        }
    }
}
