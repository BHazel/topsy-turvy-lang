using System.Collections.Generic;
using BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

namespace BWHazel.TopsyTurvy.UtopIR.Tests.Emitters;

/// <summary>
/// Tests for the <see cref="CilFunctionClassMap"/> class.
/// </summary>
public class CilFunctionClassMapTests
{
    /// <summary>
    /// Tests that <see cref="CilFunctionClassMap.Build"/> leaves out a function declared in the entry file without a namespace, so it stays on the <c>Opera</c> class.
    /// </summary>
    [Fact]
    public void Build_WithEntryFileFunctionWithoutNamespace_OmitsFunction()
    {
        Dictionary<string, string> sourceFiles = new()
        {
            ["Triple"] = "prog"
        };

        IReadOnlyDictionary<string, string> classes = CilFunctionClassMap.Build("prog", sourceFiles);

        classes.ShouldNotContainKey("Triple");
    }

    /// <summary>
    /// Tests that <see cref="CilFunctionClassMap.Build"/> maps a function from another file to a class named after that file in Pascal Case.
    /// </summary>
    [Fact]
    public void Build_WithImportedFileFunction_MapsToPascalCaseFileName()
    {
        Dictionary<string, string> sourceFiles = new()
        {
            ["Double"] = "my-helpers"
        };

        IReadOnlyDictionary<string, string> classes = CilFunctionClassMap.Build("prog", sourceFiles);

        classes["Double"].ShouldBe("MyHelpers");
    }

    /// <summary>
    /// Tests that <see cref="CilFunctionClassMap.Build"/> maps a namespaced function declared in the entry file to a class named after the entry file.
    /// </summary>
    [Fact]
    public void Build_WithEntryFileFunctionInNamespace_MapsToEntryFileClass()
    {
        Dictionary<string, string> sourceFiles = new()
        {
            ["Aesthetic*Writing*Read"] = "prog"
        };

        IReadOnlyDictionary<string, string> classes = CilFunctionClassMap.Build("prog", sourceFiles);

        classes["Aesthetic*Writing*Read"].ShouldBe("Prog");
    }

    /// <summary>
    /// Tests that <see cref="CilFunctionClassMap.Build"/> maps a namespaced function from another file to a class named after that file.
    /// </summary>
    [Fact]
    public void Build_WithImportedFileFunctionInNamespace_MapsToImportedFileClass()
    {
        Dictionary<string, string> sourceFiles = new()
        {
            ["Aesthetic*Writing*Read"] = "poems"
        };

        IReadOnlyDictionary<string, string> classes = CilFunctionClassMap.Build("prog", sourceFiles);

        classes["Aesthetic*Writing*Read"].ShouldBe("Poems");
    }

    /// <summary>
    /// Tests that <see cref="CilFunctionClassMap.Build"/> returns an empty map when there are no functions.
    /// </summary>
    [Fact]
    public void Build_WithNoFunctions_ReturnsEmptyMap()
    {
        IReadOnlyDictionary<string, string> classes = CilFunctionClassMap.Build("prog", new Dictionary<string, string>());

        classes.ShouldBeEmpty();
    }
}
