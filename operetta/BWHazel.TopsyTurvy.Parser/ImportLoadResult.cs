using System.Collections.Generic;
using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.Parser;

/// <summary>
/// The outcome of loading every file a programme imports with <c>PRAY ADMIT</c>.
/// </summary>
/// <param name="Files">The files that were loaded and parsed, each placed after the files it imports itself.</param>
/// <param name="Errors">A message for each import that could not be resolved or parsed, in the order they were met.</param>
public sealed record ImportLoadResult(IReadOnlyList<ImportedSourceFile> Files, IReadOnlyList<string> Errors);
