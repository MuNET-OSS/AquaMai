using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using MuMod.Utils;
using MuMod.Models;
using MelonLoader;
using MelonLoader.Utils;
using System.Runtime.InteropServices;


namespace MuMod;

public class Main : MelonMod
{
    public const string LoaderVersion = "1.0.0";
    public const string Description = "MuMod Loader";
    public const string Author = "MuNET Team";

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleOutputCP(uint wCodePageID);

    public override void OnEarlyInitializeMelon()
    {
        SetConsoleOutputCP(65001);

        if (CheckExistingAquaMai()) return;

        ConfigManager.Load();
        var channelType = ConfigManager.GetChannelType();

        byte[] data;

        var versionInfo = VersionApi.GetVersionInfo(channelType);

        if (versionInfo != null)
        {
            data = LoadWithVersionInfo(versionInfo);
        }
        else
        {
            // API 不可用，尝试从缓存加载
            MelonLogger.Warning("Version API unavailable, trying cache...");
            data = TryLoadFromCache();

            if (data != null)
            {
                MelonLogger.Msg("API unavailable, loaded from cache.");
            }
            else
            {
                ErrorOverlay.SetError(
                    "MuMod: 无法获取版本信息，且本地无有效缓存\n" +
                    "请检查网络连接后重试\n\n" +
                    "MuMod: Failed to fetch version info and no valid cache available\n" +
                    "Please check your network connection and try again");
                return;
            }
        }

        if (data == null) return;

        LoadAssembly(data);
    }

    /// <summary>
    /// 有版本信息时的加载流程：先查缓存，缓存没有或版本不匹配则下载
    /// </summary>
    private byte[] LoadWithVersionInfo(AquaMaiVersionInfo versionInfo)
    {
        MelonLogger.Msg($"Latest version: {versionInfo.version} (type: {versionInfo.type})");

        var data = TryLoadFromCache(versionInfo.version);

        if (data != null)
        {
            MelonLogger.Msg("Loaded from cache.");
            return data;
        }

        // 下载
        try
        {
            var downloadUrl = VersionApi.GetDownloadUrl(versionInfo);
            var sourceName = VersionApi.FastestSource == PreferredSource.Cos ? "COS" : "Cloudflare";
            MelonLogger.Msg($"Downloading {versionInfo.version} from {sourceName}...");

            using var client = new WebClient();
            data = client.DownloadData(downloadUrl);
        }
        catch (Exception ex)
        {
            ErrorOverlay.SetError(
                $"MuMod: 下载失败\n{ex.Message}\n\n" +
                $"MuMod: Failed to download\n{ex.Message}");
            return null;
        }

        if (AquaMaiSignatureV2.VerifySignature(data).Status != AquaMaiSignatureV2.VerifyStatus.Valid)
        {
            ErrorOverlay.SetError(
                "MuMod: 签名校验失败，文件可能已损坏\n\n" +
                "MuMod: Invalid signature, file may be corrupted or tampered");
            return null;
        }

        MelonLogger.Msg("Signature verified.");

        // 写入缓存
        TrySaveToCache(data);
        return data;
    }

    private const string AquaMaiName = "AquaMai";

    /// <summary>
    /// 在联网和加载之前检查是否已存在 AquaMai，避免重复加载并阻止冲突的旧实例继续初始化
    /// </summary>
    private bool CheckExistingAquaMai()
    {
        var existingMelonAssemblies = new List<MelonAssembly>();
        var locations = new List<string>();
        var seenLocations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var detected = false;
        var selfAssembly = typeof(Main).Assembly;

        void AddLocation(string rawLocation)
        {
            var formatted = FormatLocation(rawLocation);
            if (!string.IsNullOrEmpty(formatted) && seenLocations.Add(formatted))
            {
                locations.Add(formatted);
            }
        }

        // 检查 LoadedAssemblies 而非仅检查 RegisteredMelons：
        // MelonLoader 会先把所有 DLL 加入 LoadedAssemblies 并 LoadMelons，再逐个 Register；
        // 排在 MuMod 之后的副本（如 z_AquaMai.dll）此时尚未进入 RegisteredMelons。
        foreach (var masm in MelonAssembly.LoadedAssemblies)
        {
            if (masm == MelonAssembly || masm.Assembly == selfAssembly) continue;

            var isAquaMai =
                string.Equals(masm.Assembly?.GetName().Name, AquaMaiName, StringComparison.OrdinalIgnoreCase) ||
                masm.LoadedMelons.Any(m => string.Equals(m.Info?.Name, AquaMaiName, StringComparison.OrdinalIgnoreCase));

            if (!isAquaMai) continue;

            detected = true;
            if (!existingMelonAssemblies.Contains(masm))
            {
                existingMelonAssemblies.Add(masm);
            }

            var loc = !string.IsNullOrEmpty(masm.Location) ? masm.Location : TryGetAssemblyLocation(masm.Assembly);
            AddLocation(loc);
        }

        // 兜底检查已加载到当前 AppDomain 的同名程序集
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm == selfAssembly) continue;
            if (!string.Equals(asm.GetName().Name, AquaMaiName, StringComparison.OrdinalIgnoreCase)) continue;

            detected = true;
            AddLocation(TryGetAssemblyLocation(asm));
        }

        // 兜底检查已注册的 Melon
        foreach (var melon in MelonBase.RegisteredMelons)
        {
            if (melon == this) continue;
            if (!string.Equals(melon.Info?.Name, AquaMaiName, StringComparison.OrdinalIgnoreCase)) continue;

            detected = true;
            if (melon.MelonAssembly != null && !existingMelonAssemblies.Contains(melon.MelonAssembly))
            {
                existingMelonAssemblies.Add(melon.MelonAssembly);
            }
        }

        if (!detected) return false;

        if (existingMelonAssemblies.Count > 0)
        {
            // 不能在 OnEarlyInitializeMelon 里立即注销（排序在 MuMod 之后的 AquaMai 尚未 Register），
            // 也不能在 OnMelonRegistered 里注销（MelonLoader 在该事件之后才会订阅 OnApplicationStart）。
            // 在 OnPreSupportModule 时所有 mod 已完成 Register 且 OnApplicationStart 尚未触发。
            if (MelonEvents.OnPreSupportModule.Disposed)
            {
                UnregisterConflictingAssemblies(existingMelonAssemblies);
            }
            else
            {
                MelonEvents.OnPreSupportModule.Subscribe(
                    () => UnregisterConflictingAssemblies(existingMelonAssemblies),
                    unsubscribeOnFirstInvocation: true);
            }
        }

        if (locations.Count > 0)
        {
            var locationText = string.Join("\n", locations);
            ErrorOverlay.SetError(
                $"MuMod: 检测到 AquaMai 已加载，请删除现有的 AquaMai 文件后重启游戏\n{locationText}\n\n" +
                $"MuMod: AquaMai is already loaded. Please delete the existing AquaMai file and restart the game\n{locationText}");
        }
        else
        {
            ErrorOverlay.SetError(
                "MuMod: 检测到 AquaMai 已加载，请删除 Mods 目录中现有的 AquaMai.dll 后重启游戏\n\n" +
                "MuMod: AquaMai is already loaded. Please delete the existing AquaMai.dll in Mods and restart the game");
        }

        return true;
    }

    private static void UnregisterConflictingAssemblies(List<MelonAssembly> assemblies)
    {
        foreach (var masm in assemblies)
        {
            masm.UnregisterMelons("Duplicate AquaMai detected by MuMod");
        }
    }

    private static string TryGetAssemblyLocation(Assembly asm)
    {
        // 动态或内存加载的程序集访问 Location 可能抛出 NotSupportedException
        if (asm == null || asm.IsDynamic) return null;
        try
        {
            return asm.Location;
        }
        catch
        {
            return null;
        }
    }

    private static string FormatLocation(string location)
    {
        if (string.IsNullOrEmpty(location)) return null;

        var baseDir = MelonEnvironment.MelonBaseDirectory?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(baseDir) &&
            location.Length > baseDir.Length &&
            location.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) &&
            (location[baseDir.Length] == Path.DirectorySeparatorChar || location[baseDir.Length] == Path.AltDirectorySeparatorChar))
        {
            return location.Substring(baseDir.Length + 1);
        }

        return location;
    }

    private void LoadAssembly(byte[] data)
    {
        try
        {
            var asm = Assembly.Load(data);
            var masm = MelonAssembly.LoadMelonAssembly(asm.GetName().Name, asm, true);
            foreach (var melon in masm.LoadedMelons)
            {
                melon.Register();
            }
        }
        catch (Exception ex)
        {
            ErrorOverlay.SetError(
                $"MuMod: 加载程序集失败\n{ex.Message}\n\n" +
                $"MuMod: Failed to load assembly\n{ex.Message}");
        }
    }

    public override void OnInitializeMelon()
    {
        if (ErrorOverlay.HasError)
        {
            ErrorOverlay.BlockGame(HarmonyInstance);
        }
    }

    public override void OnGUI()
    {
        ErrorOverlay.Render();
    }

    // 去掉版本号前面的 "v" 前缀，方便比较
    private static string NormalizeVersion(string version)
    {
        if (version != null && version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            return version.Substring(1);
        }
        return version ?? "";
    }

    /// <summary>
    /// 从缓存加载 DLL。指定 expectedVersion 时会校验版本是否匹配，不指定则只校验签名。
    /// </summary>
    private byte[] TryLoadFromCache(string expectedVersion = null)
    {
        try
        {
            var cachePath = ConfigManager.GetCachePath();

            if (!File.Exists(cachePath))
            {
                return null;
            }

            if (expectedVersion != null)
            {
                // 读缓存 DLL 的版本号比对
                var fileInfo = FileVersionInfo.GetVersionInfo(cachePath);
                var cachedVersion = fileInfo.ProductVersion;

                if (NormalizeVersion(cachedVersion) != NormalizeVersion(expectedVersion))
                {
                    MelonLogger.Msg($"Cache version mismatch (cached: {cachedVersion}, latest: {expectedVersion}), will re-download.");
                    DeleteCache(cachePath);
                    return null;
                }
            }

            var data = File.ReadAllBytes(cachePath);
            var verifyResult = AquaMaiSignatureV2.VerifySignature(data);
            if (verifyResult.Status != AquaMaiSignatureV2.VerifyStatus.Valid)
            {
                MelonLogger.Warning($"Cache signature verification failed ({verifyResult.Status}), will re-download.");
                DeleteCache(cachePath);
                return null;
            }

            return data;
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"Failed to load from cache: {ex.Message}");
            return null;
        }
    }

    private void TrySaveToCache(byte[] data)
    {
        try
        {
            var cachePath = ConfigManager.GetCachePath();

            var dir = Path.GetDirectoryName(cachePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllBytes(cachePath, data);
            MelonLogger.Msg($"Cached to {cachePath}");
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"Failed to write cache: {ex.Message}");
        }
    }

    private static void DeleteCache(string cachePath)
    {
        try { File.Delete(cachePath); } catch { }
    }
}
