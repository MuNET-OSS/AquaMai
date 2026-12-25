using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

#nullable enable
namespace AquaMai.Mods.GameSystem.AdxHidInput;

internal sealed partial class NproWinUsb
{
    private static readonly Guid GameInterfaceGuid = new("7F2A9C41-5E3B-4D8A-9F16-3C7E5B2D9A48");

    /// <summary>只查找对应玩家的 NPro GAME 接口，避免打开固件工具使用的 COMMAND 接口。</summary>
    internal static List<string> EnumerateGamePaths(int player)
    {
        var paths = new List<string>();
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return paths;

        var product = player switch
        {
            0 => "VID_2E3C&PID_5751",
            1 => "VID_2E3C&PID_5752",
            _ => throw new ArgumentOutOfRangeException(nameof(player))
        };
        var set = SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return paths;

        try
        {
            var info = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (var index = 0; SetupDiEnumDeviceInfo(set, index, ref info); index++)
            {
                var ids = ReadProperty(set, ref info, SPDRP_HARDWAREID);
                if (!MatchesGameHardware(ids, product)) continue;
                var service = ReadProperty(set, ref info, SPDRP_SERVICE);
                if (!string.Equals(service, "WinUSB", StringComparison.OrdinalIgnoreCase)) continue;
                var name = ReadProperty(set, ref info, SPDRP_FRIENDLYNAME);
                if (name?.StartsWith("NoronDX GAME", StringComparison.OrdinalIgnoreCase) != true) continue;

                var instance = new StringBuilder(512);
                if (!SetupDiGetDeviceInstanceIdW(set, ref info, instance, instance.Capacity, out _)) continue;
                AddGamePaths(paths, product, instance.ToString(), ReadInterfaceGuids(set, ref info));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return paths;
    }

    // 复合设备的硬件 ID 可能在 PID 和 MI 之间带有 REV 字段。
    private static bool MatchesGameHardware(string? ids, string product)
    {
        if (string.IsNullOrEmpty(ids)) return false;
        var prefix = @"USB\" + product;
        var matched = false;
        foreach (var id in ids!.Split('\0'))
        {
            if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                (id.Length > prefix.Length && id[prefix.Length] != '&')) continue;
            matched = true;
            if (!IsGameInterface(id)) return false;
        }
        return matched;
    }

    // 单接口设备可能省略 MI。存在 MI 时，硬件 ID 和设备路径都必须指向 GAME。
    private static bool IsGameInterface(string id)
    {
        foreach (var part in id.Split('&'))
        {
            if (part.StartsWith("MI_", StringComparison.OrdinalIgnoreCase) &&
                !part.Equals("MI_00", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private static void AddGamePaths(List<string> paths, string product, string instance, List<Guid> guids)
    {
        if (string.IsNullOrEmpty(instance)) return;
        var prefix = @"\\?\USB#" + product;
        var seen = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        foreach (var registered in guids)
        {
            var guid = registered;
            if (CM_Get_Device_Interface_List_SizeW(out var length, ref guid, instance,
                    CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != CR_SUCCESS || length <= 1) continue;
            var buffer = new char[length];
            if (CM_Get_Device_Interface_ListW(ref guid, instance, buffer, buffer.Length,
                    CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != CR_SUCCESS) continue;

            foreach (var path in new string(buffer).Split('\0'))
            {
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || path.Length <= prefix.Length) continue;
                if (path[prefix.Length] != '#' && path[prefix.Length] != '&') continue;
                var end = path.IndexOf('#', prefix.Length);
                if (end < 0 || !IsGameInterface(path.Substring(0, end))) continue;
                if (seen.Add(path)) paths.Add(path);
            }
        }
    }

    /// <summary>保留驱动注册的接口类，同时兼容只使用固件约定 GUID 的设备。</summary>
    private static List<Guid> ReadInterfaceGuids(IntPtr set, ref SP_DEVINFO_DATA info)
    {
        var guids = new List<Guid>();
        foreach (var name in new[] { "DeviceInterfaceGUIDs", "DeviceInterfaceGUID" })
        {
            var value = ReadProperty(set, ref info, 0, name) ?? ReadRegistryValue(set, ref info, name);
            if (string.IsNullOrEmpty(value)) continue;
            foreach (var item in value!.Split(new[] { '\0', '{', '}' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Guid.TryParse(item, out var guid) && !guids.Contains(guid)) guids.Add(guid);
            }
            if (guids.Count > 0) break;
        }
        if (!guids.Contains(GameInterfaceGuid)) guids.Add(GameInterfaceGuid);
        return guids;
    }

    private static string? ReadProperty(IntPtr set, ref SP_DEVINFO_DATA info, uint property, string? custom = null)
    {
        var buffer = new byte[512];
        for (var attempt = 0; attempt < 2; attempt++)
        {
            int size;
            var ok = custom == null
                ? SetupDiGetDeviceRegistryPropertyW(set, ref info, property, out _, buffer, buffer.Length, out size)
                : SetupDiGetCustomDevicePropertyW(set, ref info, custom, 0, out _, buffer, buffer.Length, out size);
            if (ok) return Encoding.Unicode.GetString(buffer, 0, size).TrimEnd('\0');
            if (Marshal.GetLastWin32Error() != ERROR_INSUFFICIENT_BUFFER || size <= buffer.Length) break;
            buffer = new byte[size];
        }
        return null;
    }

    private static string? ReadRegistryValue(IntPtr set, ref SP_DEVINFO_DATA info, string name)
    {
        var key = SetupDiOpenDevRegKey(set, ref info, DICS_FLAG_GLOBAL, 0, DIREG_DEV, KEY_READ);
        if (key == IntPtr.Zero || key == new IntPtr(-1)) return null;
        try
        {
            var buffer = new byte[512];
            var size = (uint)buffer.Length;
            var status = RegQueryValueExW(key, name, IntPtr.Zero, out _, buffer, ref size);
            if (status == ERROR_MORE_DATA)
            {
                buffer = new byte[size];
                status = RegQueryValueExW(key, name, IntPtr.Zero, out _, buffer, ref size);
            }
            return status == ERROR_SUCCESS ? Encoding.Unicode.GetString(buffer, 0, (int)size) : null;
        }
        finally
        {
            RegCloseKey(key);
        }
    }
}
