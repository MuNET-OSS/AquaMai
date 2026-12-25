namespace AquaMai.Config.Types;

// 与 Windows 显示设置中的方向语义统一，用于游戏内旋转画面以在原生横屏输出下绕过系统旋转带来的 DWM 合成延迟
public enum DisplayOrientation
{
    None = 0,
    Portrait = 1,
    LandscapeFlipped = 2,
    PortraitFlipped = 3,
}
