using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AquaMai.Config.Types;
using HarmonyLib;
using UnityEngine;

namespace AquaMai.Core.Helpers;

public static class GuiSizes
{
    public static bool SinglePlayer { get; set; } = false;
    public static DisplayOrientation Orientation { get; set; } = DisplayOrientation.None;
    public static bool IsPortraitRotated => Orientation is DisplayOrientation.Portrait or DisplayOrientation.PortraitFlipped;
    public static float ScreenWidth => IsPortraitRotated ? Screen.height : Screen.width;
    public static float ScreenHeight => IsPortraitRotated ? Screen.width : Screen.height;
    public static float PlayerWidth => ScreenHeight / 1920f * 1080;
    public static float PlayerCenter => SinglePlayer ? ScreenWidth / 2f : ScreenWidth / 2f - PlayerWidth / 2;
    public static int FontSize => (int)(PlayerWidth * .015f);
    public static float LabelHeight => FontSize * 1.5f;
    public static float Margin => PlayerWidth * .005f;

    public static Matrix4x4 GetGuiRotationMatrix()
    {
        // 与 Window 中主相机旋转方向保持一致，让 IMGUI 的绘制和命中区同步随画面旋转
        return Orientation switch
        {
            DisplayOrientation.PortraitFlipped => Matrix4x4.TRS(new Vector3(Screen.width, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), Vector3.one),
            DisplayOrientation.LandscapeFlipped => Matrix4x4.TRS(new Vector3(Screen.width, Screen.height, 0f), Quaternion.Euler(0f, 0f, 180f), Vector3.one),
            DisplayOrientation.Portrait => Matrix4x4.TRS(new Vector3(0f, Screen.height, 0f), Quaternion.Euler(0f, 0f, 270f), Vector3.one),
            _ => Matrix4x4.identity,
        };
    }

    public readonly struct GuiRotationScope : IDisposable
    {
        private readonly bool _applied;
        private readonly Matrix4x4 _prevMatrix;

        internal GuiRotationScope(bool apply)
        {
            if (apply)
            {
                _applied = true;
                _prevMatrix = GUI.matrix;
                GUI.matrix = GetGuiRotationMatrix();
            }
            else
            {
                _applied = false;
                _prevMatrix = default;
            }
        }

        public void Dispose()
        {
            // 还原矩阵以免影响其他未适配旋转的 Mod
            if (_applied)
            {
                GUI.matrix = _prevMatrix;
            }
        }
    }

    public static GuiRotationScope BeginRotatedGui() => new(Orientation != DisplayOrientation.None);

    public static Vector2 ScreenToGuiPoint(Vector3 screenPoint)
    {
        float px = screenPoint.x;
        float py = Screen.height - screenPoint.y;
        return Orientation switch
        {
            DisplayOrientation.Portrait => new Vector2(py, Screen.width - px),
            DisplayOrientation.LandscapeFlipped => new Vector2(Screen.width - px, Screen.height - py),
            DisplayOrientation.PortraitFlipped => new Vector2(Screen.height - py, px),
            _ => new Vector2(px, py),
        };
    }

    private static Color backgroundColor = new(147 / 256f, 160 / 256f, 173 / 256f, .8f);

    public static void SetupStyles()
    {
        var buttonStyle = GUI.skin.button;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.normal.background = Texture2D.whiteTexture;
        buttonStyle.hover.background = Texture2D.whiteTexture;
        buttonStyle.active.background = Texture2D.whiteTexture;
        buttonStyle.border = new RectOffset(0, 0, 0, 0);
        buttonStyle.margin = new RectOffset(0, 0, 0, 0);
        buttonStyle.padding = new RectOffset(10, 10, 10, 10);
        buttonStyle.overflow = new RectOffset(0, 0, 0, 0);

        var boxStyle = GUI.skin.box;
        boxStyle.border = new RectOffset(0, 0, 0, 0);
        boxStyle.normal.background = Texture2D.whiteTexture;

        GUI.backgroundColor = backgroundColor;
    }

    [HarmonyPatch]
    public class BoxBackground
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            return typeof(GUI).GetMethods().Where(x => x.Name == "Box");
        }

        public static void Prefix()
        {
            GUI.backgroundColor = new Color(62 / 256f, 62 / 256f, 66 / 256f, .6f);
        }

        public static void Postfix()
        {
            GUI.backgroundColor = backgroundColor;
        }
    }
}
