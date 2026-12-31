using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AquaMai.Config.Attributes;
using AquaMai.Config.Types;
using AquaMai.Core.Attributes;
using AquaMai.Core.Helpers;
using UnityEngine;

namespace AquaMai.Mods.GameSystem.Window;

[ConfigCollapseNamespace]
[ConfigSection(
    name: "图形设置",
    en: "Resolution Settings / Windowed Mode.",
    zh: "分辨率设置 / 窗口化")]
[EnableGameVersion(23000)]
public partial class Window
{
    [ConfigEntry(
        name: "窗口模式",
        en: "Window the game.",
        zh: "窗口化游戏")]
    private static readonly bool windowed = false;

    [ConfigEntry(
        name: "无边框",
        en: "Borderless window.")]
    private static readonly bool borderless = false;

    [ConfigEntry(
        name: "宽度",
        en: """
            Window width (and height) for windowed mode, rendering resolution for fullscreen mode.
            If set to 0, windowed mode will remember the user-set size, fullscreen mode will use the current display resolution.
            If the display size is incorrect, please set it to the screen resolution.
            """,
        zh: """
            宽度（和高度）窗口化时为游戏窗口大小，全屏时为渲染分辨率
            如果设为 0，窗口化将记住用户设定的大小，全屏时将使用当前显示器分辨率
            全屏时如果显示大小不正确，请改成屏幕的分辨率（如 2160x3840）
            """)]
    private static readonly int width = 0;

    [ConfigEntry(
        name: "高度",
        en: "Height, as above.")]
    private static readonly int height = 0;

    [ConfigEntry(
        name: "独占全屏",
        en: """
            Exclusive fullscreen instead of a fullscreen window (fullscreen mode only).
            Skips desktop composition, which lowers and steadies display latency. The game minimizes when it loses focus.
            Needs the game to render on the GPU that drives the display, and Windows "fullscreen optimizations" disabled for Sinmai.exe
            (compatibility settings); otherwise Windows emulates it as a composed window, which is slower than the default.

            Due to a segatools bug, exclusive fullscreen may cause the game to hang on aime when loading.
            """,
        zh: """
            使用独占全屏而不是全屏窗口（仅全屏模式）
            跳过桌面合成，显示延迟更低更稳定。游戏失去焦点时会最小化
            需要游戏在驱动该显示器的 GPU 上渲染，并为 Sinmai.exe 禁用 Windows 的“全屏优化”（兼容性设置），
            否则 Windows 会用合成窗口模拟独占全屏，延迟反而比默认更高

            由于 segatools 的缺陷，独占全屏开启时可能导致游戏加载时卡 aime
            """)]
    private static readonly bool exclusiveFullscreen = false;

    [ConfigEntry(
        name: "画面旋转",
        en: """
            Rotate the game camera inside the game instead of rotating the display in Windows,
            matching Windows display orientation options (None, Portrait, LandscapeFlipped, PortraitFlipped).
            Allows keeping the monitor in native landscape to avoid DWM composition latency on portrait setups.
            Configured Width and Height are swapped automatically for Portrait / PortraitFlipped.
            """,
        zh: """
            在游戏内旋转画面而非在 Windows 中旋转显示器，效果与 Windows 显示设置中的方向一致
            （None 不旋转 / Portrait 纵向 / LandscapeFlipped 横向翻转 / PortraitFlipped 纵向翻转）
            让显示器保持原生横屏输出，可避免系统竖屏触发桌面合成导致的显示延迟
            选择纵向或纵向翻转时，上面设置的宽度和高度会自动互换，无需手动对调
            """)]
    public static readonly DisplayOrientation orientation = DisplayOrientation.None;

    private static bool IsRotated => orientation != DisplayOrientation.None;
    private static bool IsPortraitRotated => orientation is DisplayOrientation.Portrait or DisplayOrientation.PortraitFlipped;

    private const int GWL_STYLE = -16;
    private const uint WS_WHATEVER = 0x14CF0000;
    private const uint WS_VISIBLE = 0x10000000;
    private const uint WS_POPUP = 0x80000000;

    private static IntPtr hwnd = IntPtr.Zero;

    public static void OnBeforePatch()
    {
        GuiSizes.Orientation = orientation;
        if (windowed)
        {
            var alreadyWindowed = Screen.fullScreenMode == FullScreenMode.Windowed;
            if (width == 0 || height == 0)
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
            }
            else
            {
                alreadyWindowed = false;
                var targetWidth = IsPortraitRotated ? height : width;
                var targetHeight = IsPortraitRotated ? width : height;
                Screen.SetResolution(targetWidth, targetHeight, FullScreenMode.Windowed);
            }

            hwnd = GetWindowHandle();
            if (alreadyWindowed)
            {
                SetResizeable();
            }
            else
            {
                Task.Run(async () =>
                {
                    await Task.Delay(2000);
                    // Screen.SetResolution has delay
                    SetResizeable();
                });
            }
        }
        else
        {
            var reqWidth = IsPortraitRotated ? Window.height : Window.width;
            var reqHeight = IsPortraitRotated ? Window.width : Window.height;
            var width = reqWidth == 0 ? Display.main.systemWidth : reqWidth;
            var height = reqHeight == 0 ? Display.main.systemHeight : reqHeight;
            var refreshRate = exclusiveFullscreen ? GetPreferredRefreshRate(width, height) : 0;
            Screen.SetResolution(width, height, exclusiveFullscreen ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow, refreshRate);
        }
    }

    private static int GetPreferredRefreshRate(int width, int height)
    {
        // 独占全屏下传 0 会切到显示器最高刷新率，导致 VSync 跑在 120Hz 等非 60fps 帧率
        const int targetRefreshRate = 60;
        var resolutions = Screen.resolutions;
        if (resolutions == null) return targetRefreshRate;

        // Unity 2018.4 的 refreshRate 是整型，59.94Hz 会被截断为 59；直接传 60 匹配不到时会回退到最高刷新率
        var has59 = false;
        foreach (var res in resolutions)
        {
            if (res.width != width || res.height != height) continue;
            if (res.refreshRate == targetRefreshRate) return targetRefreshRate;
            if (res.refreshRate == 59) has59 = true;
        }
        return has59 ? 59 : targetRefreshRate;
    }

    public static void SetResizeable()
    {
        if (hwnd == IntPtr.Zero) return;
        if (borderless)
        {
            SetWindowLongPtr(hwnd, GWL_STYLE, WS_POPUP | WS_VISIBLE);
        }
        else
        {
            SetWindowLongPtr(hwnd, GWL_STYLE, WS_WHATEVER);
        }
    }

    private delegate bool EnumThreadDelegate(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern bool EnumThreadWindows(int dwThreadId, EnumThreadDelegate lpfn, IntPtr lParam);

    [DllImport("Kernel32.dll")]
    static extern int GetCurrentThreadId();

    static IntPtr GetWindowHandle()
    {
        IntPtr returnHwnd = IntPtr.Zero;
        var threadId = GetCurrentThreadId();
        EnumThreadWindows(threadId,
            (hWnd, lParam) =>
            {
                if (returnHwnd == IntPtr.Zero) returnHwnd = hWnd;
                return true;
            }, IntPtr.Zero);
        return returnHwnd;
    }

    [DllImport("user32.dll")]
    static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, uint dwNewLong);
}
