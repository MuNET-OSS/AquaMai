using System.Diagnostics;
using AquaMai.Config.Attributes;
using AquaMai.Config.Types;
using AquaMai.Core.Helpers;
using HarmonyLib;
using Main;

namespace AquaMai.Mods.Fancy;

[ConfigSection(
    name: "按键执行命令",
    en: "Execute custom commands or scripts when pressing specified keys (e.g. switching games). If binding CustomFn keys, map the physical buttons in your controller IO settings first.",
    zh: "按下指定按键时执行自定义命令或脚本（如切换游戏等）。若绑定自定义功能键，需先在控制器 IO 设置中配置对应物理按键。")]
public static class KeyCommand
{
    [ConfigEntry(
        name: "防抖间隔（毫秒）",
        en: "Minimum interval between triggers of the same binding in ms (0 to disable).",
        zh: "同一条绑定项两次触发之间的最短间隔，0 为不限制")]
    public static readonly int debounceMs = 1000;

    [ConfigEntry(
        name: "命令列表",
        en: "List of key bindings and commands to execute.",
        zh: "按键与对应命令的列表")]
    public static readonly KeyCommandEntry[] commands = [];

    // 用 Stopwatch 而非 Unity Time.time，避免游戏暂停或切场景影响防抖冷却
    private static readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    private static long[] _lastTriggerMs = [];

    public static void OnAfterPatch()
    {
        _lastTriggerMs = new long[commands.Length];
        for (int i = 0; i < _lastTriggerMs.Length; i++)
        {
            _lastTriggerMs[i] = long.MinValue;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameMainObject), "Update")]
    public static void OnUpdate()
    {
        if (commands == null || commands.Length == 0) return;

        if (_lastTriggerMs.Length != commands.Length)
        {
            _lastTriggerMs = new long[commands.Length];
            for (int i = 0; i < _lastTriggerMs.Length; i++)
            {
                _lastTriggerMs[i] = long.MinValue;
            }
        }

        var nowMs = _stopwatch.ElapsedMilliseconds;
        for (int i = 0; i < commands.Length; i++)
        {
            var item = commands[i];
            if (item == null || item.key == KeyCodeOrName.None || string.IsNullOrWhiteSpace(item.command))
            {
                continue;
            }

            if (!KeyListener.GetKeyDownOrLongPress(item.key, item.longPress))
            {
                continue;
            }

            if (debounceMs > 0 && _lastTriggerMs[i] != long.MinValue && nowMs - _lastTriggerMs[i] < debounceMs)
            {
                continue;
            }

            _lastTriggerMs[i] = nowMs;
            CommandHelper.Execute(item.command, item.hideWindow, "KeyCommand");
        }
    }
}
