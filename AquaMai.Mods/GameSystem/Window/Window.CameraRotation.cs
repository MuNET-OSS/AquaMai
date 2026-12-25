using System;
using System.Collections.Generic;
using System.Reflection;
using AquaMai.Config.Types;
using AquaMai.Core;
using AquaMai.Core.Attributes;
using AquaMai.Mods.Utils;
using HarmonyLib;
using Main;
using UnityEngine;

namespace AquaMai.Mods.GameSystem.Window;

public partial class Window
{
    private static readonly AccessTools.FieldRef<MeshButton, Vector2[]> MeshButtonVertexArrayRef =
        AccessTools.FieldRefAccess<MeshButton, Vector2[]>("vertexArray");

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

    private static void UpdateCameraTransform(Camera cam)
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
    }

    private static void RefreshMeshButtonVertices(Camera cam)
    {
        // ExteraMouseInput 将 vertexArray 存为本地坐标且每帧按 Camera.main 反算，不能覆盖为屏幕坐标
        if (cam == null || ConfigLoader.Config.GetSectionState(typeof(ExteraMouseInput)).Enabled) return;
        foreach (var button in UnityEngine.Object.FindObjectsOfType<MeshButton>())
        {
            if (button.targetGraphic is not CustomGraphic customGraphic || customGraphic.vertex == null) continue;
            var count = customGraphic.vertex.Count;
            var vertices = new Vector2[count];
            var pos = button.transform.position;
            for (var i = 0; i < count; i++)
            {
                vertices[i] = RectTransformUtility.WorldToScreenPoint(
                    cam,
                    new Vector2(pos.x + customGraphic.vertex[i].x, pos.y + customGraphic.vertex[i].y));
            }
            MeshButtonVertexArrayRef(button) = vertices;
        }
    }

    private static void ApplyCameraRotation(Camera cam)
    {
        if (cam == null || !IsRotated) return;
        UpdateCameraTransform(cam);
        RefreshAllScreenClips();
        RefreshMeshButtonVertices(cam);
    }

    // Unity 不保证 MeshButton.Awake 与 GameMainObject.Awake 的顺序；只更新相机变换以免每个按钮重复扫描场景
    [EnableIf(nameof(IsRotated))]
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MeshButton), "Awake")]
    public static void RotateCameraBeforeMeshButtonAwake()
    {
        UpdateCameraTransform(Camera.main);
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
}
