#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static class TapeCatalog
{
    internal static readonly (string Artist, string Title, string Duration)[] Tracks =
    {
        ("Evader", "Enceladus Prime", "03:40"),
        ("Evader", "For Ringalowda!", "04:16"),
        ("Evader", "Whatever happens, happens.", "06:46"),
        ("DEADLIFE feat. Tessa Hedrick", "Her Broken Smile", "04:49"),
        ("PØW", "Midnight City", "03:11"),
        ("Lupus Nocte", "Borderworld", "03:09"),
        ("Lofive", "Songs for Tiny", "02:41"),
        ("Lofive", "M", "02:57"),
        ("Ben Elson", "Chrome Dreams", "03:51"),
        ("Ben Elson", "Cosmic Countdown", "03:45"),
        ("Ben Elson", "Andromeda", "03:38")
    };

    internal static string Id(int index) => $"cooking_tape_{index + 1:00}";

    // Match whole titles, not substrings ("M" is a complete track title).
    internal static int Match(string filename)
    {
        static string Key(string s) => new string(s.Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant).ToArray());
        string key = Key(filename);
        string noNumber = Key(filename.TrimStart('0','1','2','3','4','5','6','7','8','9',' ','.','-','_'));
        for (int i = 0; i < Tracks.Length; ++i)
        {
            var (artist, title, _) = Tracks[i];
            string t = Key(title), a = Key(artist);
            if (key == Key(Id(i)) || noNumber == t || noNumber == a+t || noNumber == t+a ||
                (i == 7 && (noNumber == "jm" || noNumber == "lofivejm"))) return i;
        }
        return -1;
    }

    internal static void SkipMissing(List<string> playlist, HashSet<string> own, Func<string,bool> available)
    {
        playlist.RemoveAll(key => own.Contains(key) && !available(key));
    }
}
#endif
