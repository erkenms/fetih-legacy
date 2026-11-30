namespace Fetih.Patch;

// ini/Fetih.ini: the launcher's own settings for the game, read by the patched Conquer.exe
// (client/patches.json). Not in the manifest, so syncs leave it alone.
public static class FetihIni
{
    public const string RelativePath = "ini/Fetih.ini";

    // Frames a second; 0 is the display's refresh rate, which the game looks up itself
    public static int ReadFps(string path) =>
        int.TryParse(IniText.Load(path).Get("Fetih", "Fps"), out var fps) && fps >= 0 ? fps : 0;

    public static void WriteFps(string path, int fps)
    {
        var ini = IniText.Load(path);
        ini.Set("Fetih", "Fps", fps.ToString());
        ini.Save(path);
    }

    static readonly int[] Rates = [30, 60, 75, 90, 100, 120, 144, 165, 240];

    // The display's rate first, then 30, 60 and the common rates up to the display's
    public static IReadOnlyList<int> FpsChoices(int refresh) =>
        [0, .. Rates.Where(r => r <= 60 || r <= refresh)];
}
