using System;
using System.Collections.Generic;
using System.IO;
using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.Parser;

/// <summary>
/// Loads and parses every file imported by a Topsy Turvy programme with <c>PRAY ADMIT</c>.
/// </summary>
/// <remarks>
/// The loader never touches the file system: source text comes from a delegate, and import paths are passed
/// to it exactly as written in the source.
/// </remarks>
public static class ImportLoader
{
    /// <summary>
    /// Collects the files imported by a programme, including those imported by the imported files themselves.
    /// </summary>
    /// <param name="program">The parsed programme whose imports are followed.</param>
    /// <param name="sourceFileResolver">Resolves an import path to its source text, or <c>null</c> when the file cannot be found.</param>
    /// <param name="entryFilePath">The path of the programme itself as an import would name it, so an import cycle back to it is not loaded again, or <c>null</c> when unknown.</param>
    /// <returns>The files that could be loaded, plus a message for each import that could not.</returns>
    /// <remarks>
    /// Each path is loaded once however many files import it, so an import cycle ends. Paths are compared as
    /// written, not as full paths. An import that cannot be resolved or parsed is recorded in
    /// <see cref="ImportLoadResult.Errors"/> and skipped, so the other imports are still loaded.
    /// </remarks>
    public static ImportLoadResult CollectImports(ProgramNode program, Func<string, string?> sourceFileResolver, string? entryFilePath = null)
    {
        List<ImportedSourceFile> files = [];
        List<string> errors = [];
        HashSet<string> visited = [];
        if (entryFilePath is not null)
        {
            visited.Add(entryFilePath);
        }

        Visit(program, sourceFileResolver, files, errors, visited);
        return new(files, errors);
    }

    /// <summary>
    /// Loads the imports of one parsed file, visiting each imported file before it is added itself.
    /// </summary>
    /// <param name="program">The parsed file whose imports are followed.</param>
    /// <param name="sourceFileResolver">Resolves an import path to its source text.</param>
    /// <param name="files">The files loaded so far, which this method appends to.</param>
    /// <param name="errors">The messages for imports that failed, which this method appends to.</param>
    /// <param name="visited">The import paths already reached, which stops a file being loaded twice.</param>
    private static void Visit(ProgramNode program, Func<string, string?> sourceFileResolver, List<ImportedSourceFile> files, List<string> errors, HashSet<string> visited)
    {
        foreach (Statement statement in program.Statements)
        {
            if (statement is not ImportNode import || !visited.Add(import.FilePath))
            {
                continue;
            }

            string? source = sourceFileResolver(import.FilePath);
            if (source is null)
            {
                errors.Add($"Cannot find the admitted file '{import.FilePath}'.");
                continue;
            }

            ParseResult parseResult = new TopsyTurvyParser().TryParse(source);
            if (!parseResult.Success || parseResult.Program is null)
            {
                errors.Add($"Cannot parse the imported file '{import.FilePath}'.");
                continue;
            }

            Visit(parseResult.Program, sourceFileResolver, files, errors, visited);
            files.Add(new(Path.GetFileNameWithoutExtension(import.FilePath), parseResult.Program));
        }
    }
}
