using System.IO.Compression;
using System.Text.Json;

namespace ShiroStatus.Cards;

internal static class OsLogos
{
    private sealed record Catalogue(Dictionary<string, string> Logos, Dictionary<string, string> Aliases);

    private static readonly Lazy<Catalogue> Index = new(Load);

    public static string Resolve(IReadOnlyList<string> identities, string description, MachineOsKind family)
    {
        if (family == MachineOsKind.Windows) return MachineIcons.Windows;

        var catalogue = Index.Value;
        if (family == MachineOsKind.MacOS) return catalogue.Logos["macos"];

        foreach (var identity in identities)
            if (catalogue.Aliases.TryGetValue(Normalize(identity), out var key))
                return catalogue.Logos[key];

        var words = description.Split('·', 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var count = words.Length; count > 0; count--)
            if (catalogue.Aliases.TryGetValue(Normalize(string.Join(' ', words, 0, count)), out var key))
                return catalogue.Logos[key];

        return catalogue.Logos["linux"];
    }

    private static string Normalize(string name) =>
        string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static Catalogue Load()
    {
        using var resource = typeof(OsLogos).Assembly.GetManifestResourceStream("ShiroStatus.Assets.OsLogos.json.gz")!;
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Catalogue>(gzip)!;
    }
}
