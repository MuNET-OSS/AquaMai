using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AquaMai.Config.Attributes;
using AquaMai.Config.Types;
using AquaMai.Core;
using AquaMai.Core.Attributes;
using AquaMai.Core.Helpers;
using AquaMai.Mods.Utils;
using HarmonyLib;
using Main;
using MelonLoader;
using UnityEngine;

namespace AquaMai.Mods.GameSystem;

[ConfigSection(
    name: "图形设置",
    en: "Resolution Settings / Windowed Mode.",
    zh: "分辨率设置 / 窗口化")]
[EnableGameVersion(23000)]
public class Window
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
    private static readonly DisplayOrientation orientation = DisplayOrientation.None;

    private static bool IsRotated => orientation != DisplayOrientation.None;
    private static bool IsPortraitRotated => orientation is DisplayOrientation.Portrait or DisplayOrientation.PortraitFlipped;

    private static float GetRotationAngle()
    {
        // Unity 左手系中 Camera.main 看向 +Z，绕 Z 轴正角度旋转使画面顺时针转动，与 Windows 显示设置方向一致
        return orientation switch
        {
            DisplayOrientation.Portrait => 90f,
            DisplayOrientation.LandscapeFlipped => 180f,
            DisplayOrientation.PortraitFlipped => 270f,
            _ => 0f,
        };
    }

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
            Screen.SetResolution(width, height, exclusiveFullscreen ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow);
        }
    }

    private static void ApplyCameraRotation(Camera cam)
    {
        if (cam == null || !IsRotated) return;
        var euler = cam.transform.eulerAngles;
        cam.transform.eulerAngles = new Vector3(euler.x, euler.y, GetRotationAngle());

        // 直接由配置计算未旋转基准半宽/半高，确保在 SinglePlayer/ScreenPositionAdjust 之后或重复调用时幂等
        var isSinglePlayer = ConfigLoader.Config.GetSectionState(typeof(SinglePlayer)).Enabled;
        var isScreenPosAdjust = ConfigLoader.Config.GetSectionState(typeof(ScreenPositionAdjust)).Enabled;
        var baseHalfW = isSinglePlayer ? 540f : 1080f;
        var baseHalfH = isScreenPosAdjust
            ? (ScreenPositionAdjust.compactMode ? 540f + 225f : 960f)
            : (isSinglePlayer && SinglePlayer.HideSubMonitor ? 540f : 960f);

        if (IsPortraitRotated)
        {
            // 旋转 90°/270° 后，游戏逻辑宽落在屏幕高上、逻辑高落在屏幕宽上，需按正交高与宽高比共同约束防止裁切
            var aspect = cam.aspect > 0f ? cam.aspect : (float)Screen.width / Math.Max(1, Screen.height);
            cam.orthographicSize = Mathf.Max(baseHalfW, baseHalfH / aspect);
        }
        else
        {
            cam.orthographicSize = baseHalfH;
        }

        RefreshAllScreenClips();
    }

    // 尽早旋转主相机，确保未启用 ExteraMouseInput 时原版 MeshButton.Awake 缓存的屏幕坐标方向正确
    [EnableIf(nameof(IsRotated))]
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMainObject), "Awake")]
    public static void RotateCameraOnAwake()
    {
        ApplyCameraRotation(Camera.main);
    }

    private class CameraAspectUpdater : MonoBehaviour
    {
        private int lastWidth;
        private int lastHeight;

        private void Start()
        {
            lastWidth = Screen.width;
            lastHeight = Screen.height;
        }

        private void Update()
        {
            if (Screen.width == lastWidth && Screen.height == lastHeight) return;
            lastWidth = Screen.width;
            lastHeight = Screen.height;
            ApplyCameraRotation(Camera.main);
        }
    }

    // 必须是 public 嵌套类，Startup.CollectWantedPatches 才会扫描并注册补丁
    [EnableIf(typeof(Window), nameof(IsRotated))]
    [HarmonyPatch]
    public class CameraRotationLateInit
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            return SinglePlayer.WhateverInitialize.TargetMethods();
        }

        public static void Postfix()
        {
            var cam = Camera.main;
            ApplyCameraRotation(cam);
            if (cam != null && cam.gameObject.GetComponent<CameraAspectUpdater>() == null)
            {
                cam.gameObject.AddComponent<CameraAspectUpdater>();
            }
        }
    }

    private struct ClipEntry
    {
        public MonoBehaviour Setter;
        public float MinX;
        public float MaxX;
    }

    private static bool _clipShadersLoaded;
    private static readonly Dictionary<string, Shader> _patchedClipShaders = [];
    private static readonly List<ClipEntry> _clipEntries = [];

    private static void EnsureClipShadersLoaded()
    {
        if (_clipShadersLoaded) return;
        _clipShadersLoaded = true;
        try
        {
            using var stream = Core.BuildInfo.ModAssembly.Assembly.GetManifestResourceStream("v170clip.ab");
            if (stream == null)
            {
                MelonLogger.Warning("[Window] Embedded resource v170clip.ab not found");
                return;
            }
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            var bundle = AssetBundle.LoadFromMemory(memory.ToArray());
            if (bundle == null)
            {
                MelonLogger.Warning("[Window] Failed to load v170clip.ab AssetBundle");
                return;
            }
            foreach (var shader in bundle.LoadAllAssets<Shader>())
            {
                if (shader != null && shader.name.StartsWith("AquaMai/", StringComparison.Ordinal))
                {
                    _patchedClipShaders[shader.name.Substring("AquaMai/".Length)] = shader;
                }
            }
        }
        catch (Exception ex)
        {
            MelonLogger.Warning("[Window] Failed to load v170clip shaders: " + ex.Message);
        }
    }

    private static void RegisterClipEntry(MonoBehaviour setter, float minX, float maxX)
    {
        for (var i = _clipEntries.Count - 1; i >= 0; i--)
        {
            var existing = _clipEntries[i].Setter;
            if (existing == null)
            {
                _clipEntries.RemoveAt(i);
                continue;
            }
            if (ReferenceEquals(existing, setter))
            {
                _clipEntries[i] = new ClipEntry { Setter = setter, MinX = minX, MaxX = maxX };
                return;
            }
        }
        _clipEntries.Add(new ClipEntry { Setter = setter, MinX = minX, MaxX = maxX });
    }

    private static void RefreshAllScreenClips()
    {
        for (var i = _clipEntries.Count - 1; i >= 0; i--)
        {
            var entry = _clipEntries[i];
            if (entry.Setter == null)
            {
                _clipEntries.RemoveAt(i);
                continue;
            }
            ApplyScreenClip(entry.Setter, entry.MinX, entry.MaxX);
        }
    }

    private static void ApplyScreenClip(MonoBehaviour setter, float origMinX, float origMaxX)
    {
        var renderer = setter.GetComponent<Renderer>();
        var cam = Camera.main;
        if (renderer == null || cam == null) return;

        EnsureClipShadersLoaded();
        var supportsYClip = false;
        var materials = renderer.sharedMaterials;
        if (materials != null)
        {
            for (var i = 0; i < materials.Length; i++)
            {
                var mat = materials[i];
                if (mat == null || mat.shader == null) continue;
                if (_patchedClipShaders.TryGetValue(mat.shader.name, out var patched))
                {
                    mat.shader = patched;
                }
                if (mat.shader.name.StartsWith("AquaMai/v170BG/", StringComparison.Ordinal))
                {
                    supportsYClip = true;
                }
            }
        }

        var isSinglePlayer = ConfigLoader.Config.GetSectionState(typeof(SinglePlayer)).Enabled;
        var worldMinX = -1080f + 2160f * origMinX;
        var worldMaxX = -1080f + 2160f * origMaxX;
        var worldMinY = -960f;
        var worldMaxY = isSinglePlayer && SinglePlayer.HideSubMonitor ? 120f : 960f;

        var p0 = cam.WorldToViewportPoint(new Vector3(worldMinX, worldMinY, 0f));
        var p1 = cam.WorldToViewportPoint(new Vector3(worldMaxX, worldMaxY, 0f));
        var clipMinX = Mathf.Clamp01(Mathf.Min(p0.x, p1.x));
        var clipMaxX = Mathf.Clamp01(Mathf.Max(p0.x, p1.x));
        var clipMinY = Mathf.Clamp01(Mathf.Min(p0.y, p1.y));
        var clipMaxY = Mathf.Clamp01(Mathf.Max(p0.y, p1.y));

        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        if (supportsYClip)
        {
            block.SetFloat("_ClipMinX", clipMinX);
            block.SetFloat("_ClipMaxX", clipMaxX);
            block.SetFloat("_ClipMinY", clipMinY);
            block.SetFloat("_ClipMaxY", clipMaxY);
        }
        else if (IsPortraitRotated)
        {
            // 未知的未来版本 Shader 未能替换时优雅降级，避免按错误轴腰斩画面
            block.SetFloat("_ClipMinX", 0f);
            block.SetFloat("_ClipMaxX", 1f);
        }
        else
        {
            block.SetFloat("_ClipMinX", clipMinX);
            block.SetFloat("_ClipMaxX", clipMaxX);
        }
        renderer.SetPropertyBlock(block);
    }

    // SDEZ 1.70+ (27000) 背景 Shader 原本仅支持 X 轴裁剪；高优先级拦截原始区间，改用带 Y 轴裁剪的 Shader 按视口精确投影
    [EnableGameVersion(27000, noWarn: true)]
    [EnableIf(nameof(IsRotated))]
    [HarmonyPriority(Priority.High)]
    [HarmonyPatch("ScreenClipSetter", "SetClipX")]
    [HarmonyPrefix]
    public static bool AdjustScreenClipForRotation(MonoBehaviour __instance, float minX, float maxX)
    {
        // ScreenPositionAdjust 的离屏相机未旋转，渲染到 RT 时仍是左右分屏，交由原逻辑处理
        if (ConfigLoader.Config.GetSectionState(typeof(ScreenPositionAdjust)).Enabled) return true;
        RegisterClipEntry(__instance, minX, maxX);
        ApplyScreenClip(__instance, minX, maxX);
        return false;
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
