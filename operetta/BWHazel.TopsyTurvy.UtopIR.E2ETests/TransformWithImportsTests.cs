using System;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Parser;
using BWHazel.TopsyTurvy.UtopIR.Transformer;
using BWHazel.TopsyTurvy.UtopIR.Transformer.VariableNameFormatters;

namespace BWHazel.TopsyTurvy.UtopIR.E2ETests;

/// <summary>
/// Tests for the <see cref="TopsyTurvyToUtopIRTransformer.TransformWithImports"/> method.
/// </summary>
public class TransformWithImportsTests
{
    private const string HelpersSource = """
        HARK! "Helpers"
        PRINCIPALS
        THE CURTAIN RISES.
        IT IS MY DUTY TO PERFORM Double UNDER THE TERMS OF n AS A PEER TO FIND PEER
            AND SO I FIND SUM OF n AND n
        MY DUTY IS DISCHARGED.
        FINALE.
        """;

    private const string EntrySource = """
        HARK! "Entry"
        PRINCIPALS
          PRAY WELCOME r AS A PEER
        THE CURTAIN RISES.
        r IS APPOINTED SUMMON Double WITH 21 IF YOU PLEASE.
        AND SO I FIND r
        FINALE.
        """;

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyToUtopIRTransformer.TransformWithImports"/> method lowers an imported function before <c>Opera</c> and records its file.
    /// </summary>
    [Fact]
    public void TransformWithImports_WithAdmittedFunction_IncludesFunctionAndRecordsSourceFile()
    {
        ProgramNode entry = Parse(EntrySource);
        ImportedSourceFile helpers = new("my-helpers", Parse(HelpersSource));

        TransformResult result = new TopsyTurvyToUtopIRTransformer(new IncrementingIntVariableFormatter()).TransformWithImports(entry, "prog", [helpers]);

        result.Program.Functions.Select(function => function.Name).ShouldBe(["Double", "Opera"]);
        result.FunctionSourceFiles["Double"].ShouldBe("my-helpers");
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyToUtopIRTransformer.TransformWithImports"/> method throws when two files declare the same qualified function name.
    /// </summary>
    [Fact]
    public void TransformWithImports_WithDuplicateFunctionName_Throws()
    {
        ProgramNode entry = Parse(EntrySource);
        ImportedSourceFile first = new("one", Parse(HelpersSource));
        ImportedSourceFile second = new("two", Parse(HelpersSource));

        Should.Throw<InvalidOperationException>(() => new TopsyTurvyToUtopIRTransformer(new IncrementingIntVariableFormatter()).TransformWithImports(entry, "prog", [first, second]));
    }

    /// <summary>
    /// Parses a Topsy Turvy programme.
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
