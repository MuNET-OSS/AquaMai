using AquaMai.Config.Attributes;

namespace AquaMai.Config.Types;

public class KeyCommandEntry
{
    [ConfigEntry(
        name: "按键",
        en: "Key to trigger this command.",
        zh: "触发该命令的按键")]
    public KeyCodeOrName key = KeyCodeOrName.None;

    [ConfigEntry(
        name: "长按",
        en: "Require long press to trigger (helps prevent accidental activation).",
        zh: "开启后需长按触发，适合防止误触")]
    public bool longPress = false;

    [ConfigEntry(
        name: "隐藏窗口",
        en: "Hide the command prompt window when executing.",
        zh: "隐藏命令执行时的终端窗口")]
    public bool hideWindow = true;

    [ConfigEntry(
        name: "命令",
        en: "Command or script passed to cmd.exe /c.",
        zh: "交给 cmd.exe /c 执行的命令或脚本路径")]
    public string command = "";
}
