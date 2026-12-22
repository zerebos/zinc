namespace Zinc.Shaders;

/// <summary>Only a source error has a shader file to edit.</summary>
public sealed record ShaderProblem(string Message, string? SourceFile = null)
{
    public static ShaderProblem DrawingDisabled { get; } = new(
        "Turn on \"Low-latency drawing\" in Settings > Advanced > Rendering, then open a new terminal.");
    public static ShaderProblem NeedsNewTerminal { get; } = new(
        "Low-latency drawing is on for new terminals. Open a new terminal to use shaders.");

    public static IReadOnlyList<ShaderProblem> WithoutSwapChain(bool hasShaders, bool drawingEnabled) =>
        hasShaders ? [drawingEnabled ? NeedsNewTerminal : DrawingDisabled] : [];

    public static ShaderProblem Missing(string file) => ShaderPaths.IsBundled(file)
        ? new($"Couldn't find shader \"{Path.GetFileNameWithoutExtension(file)}\". Check the name in config.toml. Custom shaders go in the shaders folder next to config.toml.")
        : new($"Couldn't find the shader file at {file}.");

    /// <summary>The compiler includes the filename in each diagnostic. Keep it for lists and Settings.</summary>
    public string Detail => SourceFile is { } file && Message.StartsWith(Path.GetFileName(file) + ", line ", StringComparison.Ordinal)
        ? "Line " + Message[(Path.GetFileName(file).Length + ", line ".Length)..]
        : Message;
}
