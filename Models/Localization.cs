namespace GameIsland.Models;

public enum Lang
{
    Zh,
    En
}

public static class Localization
{
    public static event Action? Changed;

    private static Lang _current = Lang.Zh;

    public static Lang Current
    {
        get => _current;
        set
        {
            if (_current == value) return;
            _current = value;
            Changed?.Invoke();
        }
    }

    public static string Pick(string zh, string en)
    {
        return _current == Lang.En ? en : zh;
    }

    /// <summary>
    /// 从 "中文 / English" 格式的双语描述里，按当前语言取出对应一半。
    /// </summary>
    public static string PickDescription(string? bilingualDescription)
    {
        if (string.IsNullOrWhiteSpace(bilingualDescription))
            return string.Empty;
        var sep = " / ";
        var idx = bilingualDescription.IndexOf(sep, StringComparison.Ordinal);
        if (idx < 0) return bilingualDescription.Trim();
        if (_current == Lang.En)
            return bilingualDescription[(idx + sep.Length)..].Trim();
        return bilingualDescription[..idx].Trim();
    }
}
