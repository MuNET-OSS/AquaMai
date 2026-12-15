using System.Globalization;
using AquaMai.Core.Helpers;
using AquaMai.Core.Resources;
using AquaMai.Core.Types;
using UnityEngine;

namespace AquaMai.Mods.UX.PracticeMode;

// Music and chart time are shared by both monitors. Store one machine preset.
internal sealed class SongSpeedSetting : IPlayerSettingsItem
{
    private const string Key = "AquaMai.PracticeMode.SongSpeedPercent";
    internal static int Percent
    {
        get
        {
            var value = PlayerPrefs.GetInt(Key, 100);
            return value >= 50 && value <= 200 && value % 5 == 0 ? value : 100;
        }
    }

    private static void Change(int delta)
    {
        var next = Percent + delta;
        if (next < 50 || next > 200) return;
        PlayerPrefs.SetInt(Key, next);
        PlayerPrefs.Save();
    }

    public int Sort => 51;
    public string Name => Locale.GameSettingsNameSongSpeed;
    public string Detail => Locale.GameSettingsDetailSongSpeed;
    public string GetOptionValue(int player) => (Percent == 100 ? GameSettingsManager.DefaultTag : GameSettingsManager.NormalTag) + (Percent / 100m).ToString("0.00", CultureInfo.InvariantCulture) + Locale.SongSpeedUnit;
    public void AddOption(int player) => Change(5);
    public void SubOption(int player) => Change(-5);
    public string GetSpriteFile(int player) => "UI_OPT_E_23_06";
    public bool GetIsLeftButtonActive(int player) => Percent > 50;
    public bool GetIsRightButtonActive(int player) => Percent < 200;
    public int GetOptionValueIndex(int player) => (Percent - 50) / 5;
    public int GetOptionMax(int player) => (200 - 50) / 5 + 1;
}
