using System.Collections.Generic;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Parser;

namespace BWHazel.TopsyTurvy.Tests.Parser;

/// <summary>
/// Tests for the <see cref="ImportLoader"/> class.
/// </summary>
public class ImportLoaderTests
{
    private const string EmptyProgramme = "HARK! \"Empty\"\nPRINCIPALS\nTHE CURTAIN RISES.\nFINALE.";

    /// <summary>
    /// Tests that <see cref="ImportLoader.CollectImports"/> loads a nested import before the file that imports it.
    /// </summary>
    [Fact]
    public void CollectImports_WithNestedImport_ListsDependencyFirst()
    {
        Dictionary<string, string> files = new()
        {
            ["a.topsy"] = "HARK! \"A\"\nPRAY ADMIT \"b.topsy\"\nPRINCIPALS\nTHE CURTAIN RISES.\nFINALE.",
            ["b.topsy"] = EmptyProgramme
        };

        ImportLoadResult result = ImportLoader.CollectImports(Parse("HARK! \"Entry\"\nPRAY ADMIT \"a.topsy\"\nPRINCIPALS\nTHE CURTAIN RISES.\nFINALE."), path => files.GetValueOrDefault(path));

        result.Errors.ShouldBeEmpty();
        result.Files.Select(file => file.Name).ShouldBe(["b", "a"]);
    }

    /// <summary>
    /// Tests that <see cref="ImportLoader.CollectImports"/> loads a file once when an import cycle returns to the entry file.
    /// </summary>
    [Fact]
    public void CollectImports_WithCycleBackToEntryFile_DoesNotLoadEntryFileAgain()
    {
        Dictionary<string, string> files = new()
        {
            ["a.topsy"] = "HARK! \"A\"\nPRAY ADMIT \"entry.topsy\"\nPRINCIPALS\nTHE CURTAIN RISES.\nFINALE."
        };

        ImportLoadResult result = ImportLoader.CollectImports(
            Parse("HARK! \"Entry\"\nPRAY ADMIT \"a.topsy\"\nPRINCIPALS\nTHE CURTAIN RISES.\nFINALE."),
            path => files.GetValueOrDefault(path),
            entryFilePath: "entry.topsy");

        result.Errors.ShouldBeEmpty();
        result.Files.Select(file => file.Name).ShouldBe(["a"]);
    }

    /// <summary>
    /// Tests that <see cref="ImportLoader.CollectImports"/> records an error for a missing file and still loads the others.
    /// </summary>
    [Fact]
    public void CollectImports_WithMissingFile_RecordsErrorAndKeepsLoading()
    {
        Dictionary<string, string> files = new()
        {
            ["b.topsy"] = EmptyProgramme
        };

        ImportLoadResult result = ImportLoader.CollectImports(
            Parse("HARK! \"Entry\"\nPRAY ADMIT \"missing.topsy\"\nPRAY ADMIT \"b.topsy\"\nPRINCIPALS\nTHE CURTAIN RISES.\nFINALE."),
            path => files.GetValueOrDefault(path));

        result.Errors.Count.ShouldBe(1);
        result.Errors[0].ShouldContain("missing.topsy");
        result.Files.Select(file => file.Name).ShouldBe(["b"]);
    }

    /// <summary>
    /// Parses a programme.
    /// </summary>
    /// <param name="source">The programme source.</param>
    /// <returns>The parsed programme.</returns>
    private static ProgramNode Parse(string source)
    {
        ParseResult result = new TopsyTurvyParser().TryParse(source);
        result.Success.ShouldBeTrue();
        return result.Program!;
    }
}
