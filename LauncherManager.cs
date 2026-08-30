using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using GameIsland.Audio;
using GameIsland.Models;
using GameIsland.Native;
using GameIsland.Views;

namespace GameIsland;

internal static class LauncherManager
{
    private const int HotkeyId = 1;
    private const int TrayId = 1;
    private const uint VkG = 0x47; // G

    private static GameLauncherWindow? _window;
    private static IntPtr _hiddenHwnd;
    private static WinApi.WndProc? _wndProc;
    private static bool _initialized;
    private static bool _inClass;
    private static bool _inBreak;
    private static IntPtr _trayIcon = IntPtr.Zero;

    /// <summary>
    /// 当前是否处于上课状态（由课程事件更新）。
    /// </summary>
    public static bool IsInClass => _inClass;

    /// <summary>
    /// 当前是否处于课间状态（由课程事件更新）。
    /// </summary>
    public static bool IsInBreak => _inBreak;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        Dispatcher.UIThread.Post(() =>
        {
            CreateHiddenWindow();
            RegisterHotKey();
            var settings = GameSettings.Load();
            if (settings.TrayIconEnabled)
                AddTrayIcon();
            ParseArgs(out var launch, out var gameName);
            if (launch)
            {
                if (!string.IsNullOrEmpty(gameName))
                    ShowGame(gameName);
                else
                    Show();
            }
        });
    }

    private static void ParseArgs(out bool launch, out string? gameName)
    {
        launch = false;
        gameName = null;
        var args = Environment.GetCommandLineArgs();
        if (Array.IndexOf(args, "--gameisland-launch") >= 0)
            launch = true;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].StartsWith("--gameisland-game=", StringComparison.OrdinalIgnoreCase))
            {
                gameName = args[i]["--gameisland-game=".Length..];
                launch = true;
            }
            else if (args[i].Equals("--gameisland-game", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                gameName = args[++i];
                launch = true;
            }
        }
    }

    /// <summary>
    /// 由 ClassStateWatcher 回调，通知课程状态变化。
    /// inClass=true 表示进入上课，inBreak=true 表示进入课间；两者皆非即放学/空闲。
    /// 结合设置项执行"上课禁用"与"课间禁用"策略：任一禁用条件生效且当前处于对应时段时收起窗口。
    /// </summary>
    public static void OnClassStateChanged(bool inClass, bool inBreak = false)
    {
        _inClass = inClass;
        _inBreak = inBreak;
        var settings = GameSettings.Load();
        if ((inClass && settings.DisableInClass) || (inBreak && settings.DisableOnBreak))
            Hide();
    }

    /// <summary>
    /// 是否允许打开游戏窗口（处于"上课禁用"或"课间禁用"时段且对应开关开启时返回 false）。
    /// </summary>
    private static bool CanOpen()
    {
        var settings = GameSettings.Load();
        if (_inClass && settings.DisableInClass) return false;
        if (_inBreak && settings.DisableOnBreak) return false;
        return true;
    }

    public static void Show()
    {
        if (!CanOpen()) return;
        Dispatcher.UIThread.Post(() =>
        {
            _window ??= new GameLauncherWindow();
            if (!_window.IsVisible)
                _window.Show();
            _window.Activate();
            AudioManager.Start();
        });
    }

    public static void Hide()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _window?.Hide();
            AudioManager.Stop();
        });
    }

    public static void Toggle()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_window != null && _window.IsVisible)
                Hide();
            else
                Show();
        });
    }

    public static void ShowGame(string gameName)
    {
        if (!CanOpen()) return;
        Dispatcher.UIThread.Post(() =>
        {
            _window ??= new GameLauncherWindow();
            if (!_window.IsVisible)
                _window.Show();
            _window.Activate();
            _window.ShowGame(gameName);
            AudioManager.Start();
        });
    }

    public static void SetTrayIconVisible(bool visible)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (visible)
            {
                if (_trayIcon == IntPtr.Zero && _hiddenHwnd != IntPtr.Zero)
                    AddTrayIcon();
            }
            else
            {
                if (_trayIcon != IntPtr.Zero)
                    RemoveTrayIcon();
            }
        });
    }

    private static void CreateHiddenWindow()
    {
        _wndProc = HiddenWndProc;
        var wc = new WinApi.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WinApi.WNDCLASSEX>(),
            lpfnWndProc = _wndProc,
            hInstance = WinApi.GetModuleHandle(null),
            lpszClassName = "GameIslandHiddenMsgWnd"
        };
        WinApi.RegisterClassEx(ref wc);
        _hiddenHwnd = WinApi.CreateWindowEx(
            0, "GameIslandHiddenMsgWnd", "", 0,
            0, 0, 0, 0, WinApi.HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    private static void RegisterHotKey()
    {
        if (_hiddenHwnd == IntPtr.Zero) return;
        WinApi.RegisterHotKey(_hiddenHwnd, HotkeyId, WinApi.MOD_CONTROL | WinApi.MOD_ALT, VkG);
    }

    private static void AddTrayIcon()
    {
        if (_hiddenHwnd == IntPtr.Zero) return;
        _trayIcon = LoadTrayIcon();
        var nid = new WinApi.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<WinApi.NOTIFYICONDATA>(),
            hWnd = _hiddenHwnd,
            uID = TrayId,
            uFlags = WinApi.NIF_MESSAGE | WinApi.NIF_ICON | WinApi.NIF_TIP,
            uCallbackMessage = WinApi.WM_TRAYICON,
            hIcon = _trayIcon,
            szTip = "GameIsland 小游戏"
        };
        WinApi.Shell_NotifyIcon(WinApi.NIM_ADD, ref nid);
    }

    private static IntPtr LoadTrayIcon()
    {
        try
        {
            var loc = Assembly.GetExecutingAssembly().Location;
            var dir = Path.GetDirectoryName(loc);
            if (dir != null)
            {
                var path = Path.Combine(dir, "tray.ico");
                if (File.Exists(path))
                    return WinApi.LoadImage(IntPtr.Zero, path, WinApi.IMAGE_ICON, 0, 0, WinApi.LR_LOADFROMFILE);
            }
        }
        catch
        {
            // 图标加载失败时回退到系统默认图标
        }
        return WinApi.LoadIcon(IntPtr.Zero, new IntPtr(32512)); // IDI_APPLICATION
    }

    private static IntPtr HiddenWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WinApi.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Toggle();
            return IntPtr.Zero;
        }
        if (msg == WinApi.WM_TRAYICON)
        {
            var m = lParam.ToInt32();
            if (m == WinApi.WM_LBUTTONUP || m == WinApi.WM_LBUTTONDBLCLK)
                Toggle();
            return IntPtr.Zero;
        }
        if (msg == WinApi.WM_DESTROY)
        {
            RemoveTrayIcon();
            UnregisterHotKey();
            return IntPtr.Zero;
        }
        return WinApi.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private static void UnregisterHotKey()
    {
        if (_hiddenHwnd != IntPtr.Zero)
            WinApi.UnregisterHotKey(_hiddenHwnd, HotkeyId);
    }

    private static void RemoveTrayIcon()
    {
        if (_hiddenHwnd == IntPtr.Zero) return;
        var nid = new WinApi.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<WinApi.NOTIFYICONDATA>(),
            hWnd = _hiddenHwnd,
            uID = TrayId
        };
        WinApi.Shell_NotifyIcon(WinApi.NIM_DELETE, ref nid);
        if (_trayIcon != IntPtr.Zero)
        {
            WinApi.DestroyIcon(_trayIcon);
            _trayIcon = IntPtr.Zero;
        }
    }
}
