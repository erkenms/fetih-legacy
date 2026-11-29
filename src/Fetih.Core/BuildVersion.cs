namespace Fetih.Core;

using System.Reflection;

public static class BuildVersion
{
    public static string Current { get; } = Read();

    private static string Read()
    {
        var info = Assembly.GetEntryAssembly()
            ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(info))
            return "dev";
        int plus = info.IndexOf('+');
        if (plus < 0 || plus + 1 >= info.Length)
            return "dev";
        string rev = info[(plus + 1)..];
        return rev.Length > 12 ? rev[..7] : rev;
    }
}
