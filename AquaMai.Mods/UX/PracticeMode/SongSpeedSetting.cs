using System.Globalization;
using AquaMai.Core.Helpers;
using AquaMai.Core.Resources;
using AquaMai.Core.Types;

namespace AquaMai.Mods.UX.PracticeMode;

// Music and chart time are shared by both monitors. Store one machine preset.
internal sealed class SongSpeedSetting : IPlayerSettingsItem
{
    private static int percent = 100;
    internal static int Percent => percent;

    private static void Change(int delta)
    {
        var next = percent + delta;
        if (next < 50 || next > 200) return;
        percent = next;
    }

    public int Sort => 501;
    public string Name => Locale.GameSettingsNameSongSpeed;
    public string Detail => Locale.GameSettingsDetailSongSpeed;
    public string GetOptionValue(int player) => (Percent == 100 ? GameSettingsManager.DefaultTag : GameSettingsManager.NormalTag) + (Percent / 100m).ToString("0.00", CultureInfo.InvariantCulture) + "×";
    public void AddOption(int player) => Change(5);
    public void SubOption(int player) => Change(-5);
    public string GetSpriteFile(int player) => "UI_OPT_E_23_06";
    public bool GetIsLeftButtonActive(int player) => Percent > 50;
    public bool GetIsRightButtonActive(int player) => Percent < 200;
    public int GetOptionValueIndex(int player) => (Percent - 50) / 5;
    public int GetOptionMax(int player) => (200 - 50) / 5 + 1;
}
