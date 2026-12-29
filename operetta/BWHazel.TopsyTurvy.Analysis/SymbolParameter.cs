using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.Analysis;

/// <summary>
/// Represents a parameter of a function symbol.
/// </summary>
/// <param name="Name">The parameter name.</param>
/// <param name="Type">The type of the parameter.</param>
public record SymbolParameter(string Name, TopsyTurvyType Type);
