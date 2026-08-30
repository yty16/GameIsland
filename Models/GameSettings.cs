using System.IO;
using System.Text.Json;

namespace GameIsland.Models;

public class GameSettings
{
    private const string _antiCounterfeit = "yty7816";

    // 单例：所有组件共享同一实例，避免"旧对象 Save 覆盖新设置"的竞态。
    private static GameSettings? _current;
    private static readonly object _lock = new();

    public Lang Language { get; set; } = Lang.Zh;

    public int SnakeSpeedMs { get; set; } = 150;

    public bool MusicEnabled { get; set; } = true;

    public bool SfxEnabled { get; set; } = true;

    public int MusicVolume { get; set; } = 70;

    public bool TrayIconEnabled { get; set; } = true;

    // 上课时禁用游戏（上课自动收起并禁止打开）
    public bool DisableInClass { get; set; } = false;

    // 课间禁用游戏（课间自动收起并禁止打开）
    public bool DisableOnBreak { get; set; } = false;

    public int BestSnakeScore { get; set; } = 0;

    public int Best2048Score { get; set; } = 0;

    public int Merit { get; set; } = 0;

    public int AutoTapMs { get; set; } = 500;

    public int TodayMerit { get; set; } = 0;

    public string MeritDate { get; set; } = "";

    public int ReactionBestMs { get; set; } = 0;

    public Dictionary<string, int> HighScores { get; set; } = new();

    public int GetBest(string key) => HighScores.TryGetValue(key, out var v) ? v : 0;

    public bool UpdateBest(string key, int value)
    {
        if (value > GetBest(key))
        {
            HighScores[key] = value;
            return true;
        }
        return false;
    }

    // 越小越好的纪录（步数/次数/用时）。未设置时 GetBest 返回 0，
    // 因此以 cur <= 0 视为"尚无纪录"，首个正值直接写入，之后取更小值。
    public bool UpdateBestMin(string key, int value)
    {
        if (value <= 0) return false;
        var cur = GetBest(key);
        if (cur <= 0 || value < cur)
        {
            HighScores[key] = value;
            return true;
        }
        return false;
    }

    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClassIsland", "Plugins", "GameIsland");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    public static string DataDirectory => SettingsDir;

    public static string MusicDirectory => Path.Combine(SettingsDir, "Music");

    /// <summary>
    /// 加载设置（单例：多次调用返回同一实例，避免竞态覆盖）。
    /// 若需强制从磁盘重读（如已知外部进程修改了 settings.json），调用 <see cref="Reload"/>。
    /// </summary>
    public static GameSettings Load()
    {
        lock (_lock)
        {
            if (_current != null) return _current;
            _current = LoadFresh();
            return _current;
        }
    }

    /// <summary>强制从磁盘重新读取，丢弃当前内存实例（下次 Load 会重建）。</summary>
    public static void Reload()
    {
        lock (_lock) { _current = null; }
    }

    private static GameSettings LoadFresh()
    {
        GameSettings? settings = null;
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                settings = JsonSerializer.Deserialize<GameSettings>(json);
            }
        }
        catch (Exception)
        {
        }

        settings ??= new GameSettings();
        var today = DateTime.Today.ToString("yyyy-MM-dd");
        if (settings.MeritDate != today)
        {
            settings.TodayMerit = 0;
            settings.MeritDate = today;
        }
        Localization.Current = settings.Language;
        return settings;
    }

    /// <summary>保存当前单例到磁盘。</summary>
    public void Save()
    {
        lock (_lock)
        {
            // 确保写入的是当前单例（防止持有旧引用的组件误写）
            try
            {
                Directory.CreateDirectory(SettingsDir);
                var json = JsonSerializer.Serialize(_current ?? this, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>
    /// 重置全部游戏最高纪录（分数 / 步数 / 反应时间等），但保留功德、语言、音乐等个人偏好设置。
    /// </summary>
    public void ResetAllRecords()
    {
        HighScores.Clear();
        BestSnakeScore = 0;
        Best2048Score = 0;
        ReactionBestMs = 0;
        Save();
    }
}
