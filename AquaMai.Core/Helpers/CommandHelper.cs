using System;
using System.Diagnostics;
using MelonLoader;

namespace AquaMai.Core.Helpers;

public static class CommandHelper
{
    public static void Execute(string command, bool hideWindow = true, string logTag = "Command")
    {
        if (string.IsNullOrWhiteSpace(command)) return;

        try
        {
#if DEBUG
            MelonLogger.Msg($"[{logTag}] Executing: {command}");
#else
            MelonLogger.Msg($"[{logTag}] Executing command");
#endif
            using var process = new System.Diagnostics.Process();
            process.StartInfo.FileName = "cmd.exe";
            process.StartInfo.Arguments = "/c " + command;
            process.StartInfo.UseShellExecute = true;
            process.StartInfo.WindowStyle = hideWindow ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal;
            process.StartInfo.WorkingDirectory = Environment.CurrentDirectory;
            process.Start();
        }
        catch (Exception e)
        {
#if DEBUG
            MelonLogger.Error($"[{logTag}] Failed to execute '{command}': {e}");
#else
            MelonLogger.Error($"[{logTag}] Failed to execute command: {e}");
#endif
        }
    }
}
