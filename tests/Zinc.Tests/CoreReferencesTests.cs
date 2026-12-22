using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Zinc.Tests;

/// <summary>Zinc.Core stays free of UI frameworks, so it runs without a window and could run under another front end.</summary>
public class CoreReferencesTests
{
    /// <summary>The namespaces of WinUI, the system's own UI types, and Win2D.</summary>
    private static readonly string[] UiNamespaces = ["Microsoft.UI", "Windows.UI", "Microsoft.Graphics.Canvas"];

    [Fact]
    public void CoreNamesNoUiType()
    {
        // Every type another assembly provides is listed in Core's metadata, wherever the code uses that type.
        using var file = File.OpenRead(typeof(Config).Assembly.Location);
        using var pe = new PEReader(file);
        var metadata = pe.GetMetadataReader();
        var found = metadata.TypeReferences
            .Select(handle => metadata.GetTypeReference(handle))
            .Select(type => $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}")
            .Where(name => UiNamespaces.Any(ui => name.StartsWith(ui + ".", StringComparison.Ordinal)))
            .Order()
            .ToList();

        Assert.True(found.Count == 0, "Zinc.Core names UI types, which belong in src/Zinc: " + string.Join(", ", found));
    }
}
