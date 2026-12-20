namespace Zinc.Shaders;

/// <summary>Only a source error has a file to edit. Missing files and renderer errors lead back to the config.</summary>
public sealed record ShaderProblem(string Message, string? SourceFile = null)
{
    public static ShaderProblem Missing(string file) => ShaderPaths.IsBundled(file)
        ? new($"Couldn't find shader \"{Path.GetFileNameWithoutExtension(file)}\". Check the name in config.toml. Custom shaders go in the shaders folder next to config.toml.")
        : new($"Couldn't find the shader file at {file}.");

    /// <summary>The compiler includes the filename in each diagnostic. Keep it for lists and Settings.</summary>
    public string Detail => SourceFile is { } file && Message.StartsWith(Path.GetFileName(file) + ", line ", StringComparison.Ordinal)
        ? "Line " + Message[(Path.GetFileName(file).Length + ", line ".Length)..]
        : Message;
}
