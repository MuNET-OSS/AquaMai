using System;
using System.Collections.Generic;
using System.Collections;
using HarmonyLib;
using Manager;
using MelonLoader;
using UnityEngine;
using AquaMai.Config.Attributes;
using AquaMai.Core;
using AquaMai.Core.Helpers;
using AquaMai.Core.Resources;

namespace AquaMai.Mods.GameSystem;

[ConfigSection(
    name: "自定义摄像头",
    en: """
        Use custom CameraId rather than the default ones.
        If enabled, you can customize the game to use the specified camera.
        """,
    zh: """
        使用自定义的摄像头 ID 而不是默认的
        启用后可以指定游戏使用的摄像头
        """)]
public class CustomCameraId
{
    [ConfigEntry(
        name: "打印摄像头列表",
        en: "Print the camera list to the log when starting, can be used as a basis for modification.",
        zh: "启动时打印摄像头列表到日志中，可以作为修改的依据")]
    public static bool printCameraList;

    [ConfigEntry(
        en: "DX Pass 1P.",
        name: "DX Pass 1P")]
    public static int leftQrCamera;

    [ConfigEntry(
        en: "DX Pass 2P.",
        name: "DX Pass 2P")]
    public static int rightQrCamera;

    [ConfigEntry(
        en: "Player Camera.",
        name: "玩家摄像头")]
    public static int photoCamera;

    [ConfigEntry(
        en: "WeChat QRCode Camera.",
        name: "二维码扫描器")]
    public static int chimeCamera;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CameraManager), "CameraInitialize")]
    public static bool CameraInitialize(CameraManager __instance, ref IEnumerator __result)
    {
        __result = CameraInitialize(__instance);
        return false;
    }

    private static IEnumerator CameraInitialize(CameraManager __instance)
    {
        if (WebCamTexture.devices.Length == 0)
        {
            MelonLogger.Warning("[CustomCameraId] No camera detected, camera initialization failed.");
            MessageHelper.ShowMessage(Locale.NoCamera, title: "CustomCameraId");
            CameraManager.IsReady = true;
            yield break;
        }

        // 在方法调用时读取配置字段，确保已拿到配置解析后的值
        (string configEntry, int deviceId, string cameraTypeName)[] cameraConfigs =
        [
            ("LeftQrCamera", leftQrCamera, "QRLeft"),
            ("RightQrCamera", rightQrCamera, "QRRight"),
            ("PhotoCamera", photoCamera, "Photo"),
            ("ChimeCamera", chimeCamera, "Chime"),
        ];

        var textureCache = new WebCamTexture[WebCamTexture.devices.Length];
        SortedDictionary<CameraManager.CameraTypeEnum, WebCamTexture> webCamTextures = [];
        foreach (var (configEntry, deviceId, cameraTypeName) in cameraConfigs)
        {
            if (deviceId < 0 || deviceId >= WebCamTexture.devices.Length)
            {
                MelonLogger.Warning($"[CustomCameraId] Ignoring custom camera {configEntry}: camera ID {deviceId} out of range");
                continue;
            }

            if (!Enum.TryParse<CameraManager.CameraTypeEnum>(cameraTypeName, out var cameraType))
            {
                MelonLogger.Warning($"[CustomCameraId] Ignoring custom camera {configEntry}: camera type {cameraTypeName} not present");
                continue;
            }

            if (textureCache[deviceId] != null)
            {
                webCamTextures[cameraType] = textureCache[deviceId];
            }
            else
            {
                var webCamTexture = new WebCamTexture(WebCamTexture.devices[deviceId].name);
                webCamTextures[cameraType] = webCamTexture;
                textureCache[deviceId] = webCamTexture;
            }
        }

        // CameraManager.Reset 已按 MaxCameraNum 分配好数组，直接按 CameraTypeEnum 槽位写入以避免禁用部分摄像头时错位或越界
        var webcamtex = Traverse.Create(__instance).Field("_webcamtex").GetValue<WebCamTexture[]>();
        foreach (var (cameraType, webCamTexture) in webCamTextures)
        {
            int index = (int)cameraType;
            if (index < 0 || index >= webcamtex.Length)
            {
                continue;
            }
            __instance.isAvailableCamera[index] = true;
            __instance.cameraProcMode[index] = CameraManager.CameraProcEnum.Good;
            CameraManager.DeviceId[index] = index;
            webcamtex[index] = webCamTexture;
        }

        CameraManager.IsReady = true;
        yield break;
    }

    private static CameraParameter _gameCameraParam;
    private static CameraParameter _qrCameraParam;

    // 修复分辨率问题，比如说扫码扫不出来
    [HarmonyPostfix]
    [HarmonyPatch(typeof(CameraManager), "Initialize")]
    public static void SetCameraResolution()
    {
        var qrParamField = AccessTools.Field(typeof(CameraManager), "QrCameraParam");
        if (qrParamField != null &&
            WebCamTexture.devices.TryGetValue(Enum.TryParse<CameraManager.CameraTypeEnum>("Chime", out _) ? chimeCamera : leftQrCamera, out var qrDevice))
        {
            WebCamTexture qrTexture = new WebCamTexture(qrDevice.name);
            qrTexture.Play();
            _qrCameraParam = new CameraParameter(qrTexture.width, qrTexture.height, (int)qrTexture.requestedFPS);
            qrParamField.SetValue(null, _qrCameraParam);
            qrTexture.Stop();
        }

        var gameParamField = AccessTools.Field(typeof(CameraManager), "GameCameraParam");
        if (gameParamField != null &&
            WebCamTexture.devices.TryGetValue(photoCamera, out var gameDevice))
        {
            WebCamTexture gameTexture = new WebCamTexture(gameDevice.name);
            gameTexture.Play();
            _gameCameraParam = new CameraParameter(gameTexture.width, gameTexture.height, (int)gameTexture.requestedFPS);
            gameParamField.SetValue(null, _gameCameraParam);
            gameTexture.Stop();
        }
    }

    public static void OnBeforePatch()
    {
        if (!printCameraList)
        {
            return;
        }

        WebCamDevice[] devices = WebCamTexture.devices;
        string cameraList = "Connected Web Cameras:\n";
        for (int i = 0; i < devices.Length; i++)
        {
            WebCamDevice webCamDevice = devices[i];
            WebCamTexture webCamTexture = new WebCamTexture(webCamDevice.name);
            webCamTexture.Play();
            cameraList += "==================================================\n";
            cameraList += "Name: " + webCamDevice.name + "\n";
            cameraList += $"ID: {i}\n";
            cameraList += $"Resolution: {webCamTexture.width} * {webCamTexture.height}\n";
            cameraList += $"FPS: {webCamTexture.requestedFPS}\n";
            webCamTexture.Stop();
        }

        cameraList += "==================================================";

        foreach (var line in cameraList.Split('\n'))
        {
            MelonLogger.Msg($"[CustomCameraId] {line}");
        }
    }
}