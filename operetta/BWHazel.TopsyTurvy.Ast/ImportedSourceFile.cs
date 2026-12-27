namespace BWHazel.TopsyTurvy.Ast;

/// <summary>
/// A Topsy Turvy file imported via <c>PRAY ADMIT</c>, parsed and ready to be used with the programme that imports it.
/// </summary>
/// <param name="Name">The file name without directory or extension, which identifies where each of its functions came from.</param>
/// <param name="Program">The parsed contents of the file.</param>
public sealed record ImportedSourceFile(string Name, ProgramNode Program);
