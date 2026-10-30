using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Parser;
using BWHazel.TopsyTurvy.TypeChecker;

namespace BWHazel.TopsyTurvy.Tests.TypeChecker;

/// <summary>
/// Array declaration, assignment and length tests for the <see cref="TopsyTurvyTypeChecker"/> class.
/// </summary>
public class TypeCheckerArrayTests
{
    private readonly TopsyTurvyParser parser = new();

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when one array variable
    /// is assigned to another with a different element type.
    /// </summary>
    [Fact]
    public void Check_WithArrayAssignmentOfMismatchedElementType_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 IF YOU PLEASE.
            PRAY WELCOME words AS A LITTLE LIST OF YARN
            words IS APPOINTED numbers
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method succeeds when one array variable is
    /// assigned to another with the same element type.
    /// </summary>
    [Fact]
    public void Check_WithArrayAssignmentOfMatchingElementType_Succeeds()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 IF YOU PLEASE.
            PRAY WELCOME others AS A LITTLE LIST OF PEER
            others IS APPOINTED numbers
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when an array
    /// <c>BEING</c> initialiser element is not assignable to the declared element type.
    /// </summary>
    [Fact]
    public void Check_WithMismatchedInitialValueType_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 AND "two" IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when an array
    /// <c>BEING</c> initialiser refers to an undeclared name.
    /// </summary>
    [Fact]
    public void Check_WithUndeclaredNameInInitialValue_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 AND missing IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when <c>RECKONING OF</c>
    /// is applied to a variable that is neither an array nor a string.
    /// </summary>
    [Fact]
    public void Check_WithReckoningOfScalar_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME count AS A PEER BEING 3
            PRAY WELCOME total AS A PEER BEING RECKONING OF count
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method infers a <c>PEER</c> type for
    /// <c>RECKONING OF</c> applied to an array, so it can initialise an integer variable.
    /// </summary>
    [Fact]
    public void Check_WithReckoningOfArray_InfersInteger()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 AND 2 IF YOU PLEASE.
            PRAY WELCOME total AS A PEER BEING RECKONING OF numbers
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when the integer result of
    /// <c>RECKONING OF</c> initialises a <c>YARN</c> variable, proving the expression now has an inferred type.
    /// </summary>
    [Fact]
    public void Check_WithReckoningOfArrayAssignedToYarn_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 AND 2 IF YOU PLEASE.
            PRAY WELCOME text AS A YARN BEING RECKONING OF numbers
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Runs the type checker on the given source code and returns the result.
    /// </summary>
    /// <param name="source">The source code to check.</param>
    /// <returns>The result of the type check.</returns>
    private TypeCheckResult Check(string source)
    {
        ProgramNode program = this.parser.Parse(source);
        TopsyTurvyTypeChecker typeChecker = new();
        return typeChecker.Check(program);
    }
}
