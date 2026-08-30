using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GameIsland.Models;
using ClassIsland.Core.Attributes;
using SkiaSharp;

namespace GameIsland.Helpers;

internal static class ShortcutHelper
{
    public static string HostExePath => Process.GetCurrentProcess().MainModule?.FileName ?? "";

    public static string DesktopPath => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    // 插件图标（与悬浮窗标题栏图标一致），位于插件目录下 icon.png
    private static string PluginIconPath()
    {
        var asmLoc = typeof(ShortcutHelper).Assembly.Location;
        var dir = Path.GetDirectoryName(asmLoc) ?? "";
        var p = Path.Combine(dir, "icon.png");
        return File.Exists(p) ? p : HostExePath;
    }

    public static void CreateLauncherShortcut()
    {
        var lnk = Path.Combine(DesktopPath, "GameIsland 小游戏.lnk");
        var host = HostExePath;
        // 合集快捷方式使用 GameIsland 插件图标（转成 .ico 以确保 Windows 快捷方式能显示）
        CreateShortcut(lnk, host, "--uri \"classisland://plugins/GameIsland/launch\"",
            "GameIsland 小游戏", EnsurePluginIcon());
    }

    private static string EnsurePluginIcon()
    {
        var dir = Path.Combine(GameSettings.DataDirectory, "Icons");
        Directory.CreateDirectory(dir);
        var ico = Path.Combine(dir, "GameIsland.ico");
        if (!File.Exists(ico))
        {
            try
            {
                var asmLoc = typeof(ShortcutHelper).Assembly.Location;
                var src = Path.Combine(Path.GetDirectoryName(asmLoc) ?? "", "icon.png");
                if (File.Exists(src))
                {
                    // 先把插件图标解码并缩放成 256x256 PNG，再包成标准 .ico（PNG 内嵌型，Windows 原生支持）
                    var png = Path.Combine(dir, "GameIsland.png");
                    using var bmp = SKBitmap.Decode(src);
                    using var resized = new SKBitmap(256, 256, SKColorType.Rgba8888, SKAlphaType.Premul);
                    using (var c = new SKCanvas(resized))
                    {
                        c.Clear(SKColors.Transparent);
                        c.DrawBitmap(bmp, new SKRect(0, 0, 256, 256), SKRect.Create(0, 0, bmp.Width, bmp.Height), null);
                    }
                    using var img = SKImage.FromBitmap(resized);
                    using var data = img.Encode(SKEncodedImageFormat.Png, 100);
                    File.WriteAllBytes(png, data.ToArray());
                    WriteIcoFromPng(png, ico);
                }
            }
            catch { /* 失败回退 */ }
        }
        return File.Exists(ico) ? ico : PluginIconPath();
    }

    public static void CreateGameShortcut(string gameName)
    {
        if (string.IsNullOrWhiteSpace(gameName)) return;
        // 命名：游戏名 + [gameisland]
        var lnk = Path.Combine(DesktopPath, $"{gameName}[gameisland].lnk");
        var host = HostExePath;
        // 游戏名可能含中文，需 URL 编码进 URI 路径段；UriNavBridge 会两路解码匹配。
        var encoded = Uri.EscapeDataString(gameName);
        // 使用游戏自身的图标（emoji 渲染成 .ico）
        var iconPath = EnsureGameIcon(gameName);
        CreateShortcut(lnk, host, $"--uri \"classisland://plugins/GameIsland/game/{encoded}\"",
            $"{gameName}[gameisland]", iconPath);
    }

    // ---- 游戏图标：把 GameCatalog 里的 emoji 渲染成 .ico（PNG 内嵌，Windows 原生支持） ----

    private static string EnsureGameIcon(string gameName)
    {
        var emoji = ResolveGameEmoji(gameName);
        var dir = Path.Combine(GameSettings.DataDirectory, "Icons");
        Directory.CreateDirectory(dir);
        var safe = Uri.EscapeDataString(gameName);
        var png = Path.Combine(dir, $"{safe}.png");
        var ico = Path.Combine(dir, $"{safe}.ico");
        if (!File.Exists(ico))
        {
            try
            {
                // 渲染成 PNG 后包成标准 .ico（.lnk 只认 .ico/.exe/.dll，裸 PNG 不显示）
                RenderEmojiIcon(emoji, png);
                WriteIcoFromPng(png, ico);
            }
            catch { /* 渲染失败则回退到插件图标 */ }
        }
        return File.Exists(ico) ? ico : PluginIconPath();
    }

    private static string ResolveGameEmoji(string gameName)
    {
        try
        {
            var asm = typeof(ShortcutHelper).Assembly;
            foreach (var t in asm.GetTypes())
            {
                if (t.IsAbstract || t.IsInterface) continue;
                var attr = (ComponentInfo?)Attribute.GetCustomAttribute(t, typeof(ComponentInfo));
                if (attr != null && attr.Name == gameName)
                    return GameCatalog.GetEntry(t).Icon;
            }
        }
        catch { /* 忽略，回退默认 */ }
        return "🎮";
    }

    private static void RenderEmojiIcon(string emoji, string pngPath)
    {
        const int size = 256;
        const float padding = size * 0.1f; // 四周留 10% 边距，防止裁切

        var typeface = SKTypeface.FromFamilyName("Segoe UI Emoji") ?? SKTypeface.Default;
        using var paint = new SKPaint { IsAntialias = true };

        // 第一步：用足够大的字体测量 emoji 实际边界
        using var probeFont = new SKFont(typeface, size);
        var rawBounds = new SKRect();
        paint.MeasureText(emoji, ref rawBounds);

        // 第二步：按可用区域自适应缩放（确保完整显示在画布内）
        var avail = size - 2 * padding;
        var scale = Math.Min(avail / rawBounds.Width, avail / rawBounds.Height);
        if (scale > 1) scale = 1; // 不放大
        var fontSize = size * scale;

        // 第三步：用缩放后的字体绘制
        using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        using var font = new SKFont(typeface, fontSize) { Edging = SKFontEdging.Antialias, Subpixel = true };
        var bounds = new SKRect();
        paint.MeasureText(emoji, ref bounds);
        var x = (size - bounds.Width) / 2f - bounds.Left;
        var y = (size - bounds.Height) / 2f - bounds.Top;
        canvas.DrawText(emoji, x, y, font, paint);
        canvas.Flush();

        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(pngPath, data.ToArray());
    }

    // 把 PNG 字节包成标准 .ico（PNG 内嵌型，Windows 原生支持）。
    // .lnk 的 SetIconLocation 只认 .ico/.exe/.dll，不认裸 PNG，所以必须走这一步。
    private static void WriteIcoFromPng(string pngPath, string icoPath)
    {
        var png = File.ReadAllBytes(pngPath);
        // ICONDIR(6) + ICONDIRENTRY(16) = 22 字节
        var header = new byte[22];
        using (var ms = new MemoryStream(header))
        using (var w = new BinaryWriter(ms))
        {
            w.Write((ushort)0);          // reserved
            w.Write((ushort)1);          // type = icon
            w.Write((ushort)1);          // image count
            w.Write((byte)0);            // width  (0 表示 256)
            w.Write((byte)0);            // height (0 表示 256)
            w.Write((byte)0);            // color count
            w.Write((byte)0);            // reserved
            w.Write((ushort)1);          // color planes
            w.Write((ushort)32);         // bits per pixel
            w.Write((uint)png.Length);   // bytes in resource
            w.Write((uint)22);           // image data offset
        }
        File.WriteAllBytes(icoPath, header.Concat(png).ToArray());
    }


    private static void CreateShortcut(string lnkPath, string target, string args, string description, string iconPath)
    {
        if (string.IsNullOrEmpty(target) || !File.Exists(target)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)!);
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(target);
            link.SetArguments(args);
            link.SetDescription(description);
            link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            link.SetIconLocation(iconPath, 0);
            ((IPersistFile)link).Save(lnkPath, true);
        }
        catch
        {
            // 创建失败时静默忽略，避免阻塞设置页
        }
    }
}

[ComImport, Guid("00021401-0000-0000-C000-000000000046")]
internal class ShellLink { }

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
internal interface IShellLinkW
{
    void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
    void GetIDList(out IntPtr ppidl);
    void SetIDList(IntPtr pidl);
    void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
    void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
    void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
    void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
    void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
    void GetHotkey(out short pwHotkey);
    void SetHotkey(short wHotkey);
    void GetShowCmd(out int piShowCmd);
    void SetShowCmd(int iShowCmd);
    void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
    void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
    void Resolve(IntPtr hwnd, uint fFlags);
    void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010B-0000-0000-C000-000000000046")]
internal interface IPersistFile
{
    void GetClassID(out Guid pClassID);
    void IsDirty();
    void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
    void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
    void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
    void GetCurFile([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFileName);
}
