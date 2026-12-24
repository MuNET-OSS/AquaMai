using System;
using System.Collections.Generic;
using System.IO;
using AquaMai.Core;
using AquaMai.Core.Attributes;
using AquaMai.Mods.Utils;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace AquaMai.Mods.GameSystem.Window;

public partial class Window
{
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

        var worldMinX = -1080f + 2160f * origMinX;
        var worldMaxX = -1080f + 2160f * origMaxX;
        const float worldMinY = -960f;
        const float worldMaxY = 960f;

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
        // 单人模式已由 SinglePlayer 放开 1P 裁剪且隐藏了 2P，无需加载/替换 Shader
        if (ConfigLoader.Config.GetSectionState(typeof(SinglePlayer)).Enabled) return true;
        RegisterClipEntry(__instance, minX, maxX);
        ApplyScreenClip(__instance, minX, maxX);
        return false;
    }
}
