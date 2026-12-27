using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Parser;
using BWHazel.TopsyTurvy.TypeChecker;

namespace BWHazel.TopsyTurvy.Tests.TypeChecker;

/// <summary>
/// Pointer-typed function parameter and return-value tests for the <see cref="TopsyTurvyTypeChecker"/> class.
/// </summary>
public class TypeCheckerPointerFunctionTests
{
    private readonly TopsyTurvyParser parser = new();

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method succeeds when a pointer parameter is dereferenced and written through inside the function body.
    /// </summary>
    [Fact]
    public void Check_WithPointerParameterReadAndWrittenInsideBody_Succeeds()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM increment UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED SUM OF VIEW FROM target AND 1
            MY DUTY IS DISCHARGED.
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method succeeds when an address-of expression is passed directly as a pointer argument.
    /// </summary>
    [Fact]
    public void Check_WithAddressOfPassedAsArgument_Succeeds()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM increment UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED SUM OF VIEW FROM target AND 1
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 1
            SUMMON increment WITH GALLERY PICTURE TO counter IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method succeeds when a pointer variable is passed as a pointer argument.
    /// </summary>
    [Fact]
    public void Check_WithPointerVariablePassedAsArgument_Succeeds()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM increment UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED SUM OF VIEW FROM target AND 1
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 1
            PRAY WELCOME handle AS A GALLERY PICTURE OF PEER BEING GALLERY PICTURE TO counter
            SUMMON increment WITH handle IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when a pointer argument's pointee type differs from the declared parameter pointee type.
    /// </summary>
    [Fact]
    public void Check_WithMismatchedPointeeTypeArgument_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM increment UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED SUM OF VIEW FROM target AND 1
            MY DUTY IS DISCHARGED.

            PRAY WELCOME name AS A YARN BEING "Ko-Ko"
            SUMMON increment WITH GALLERY PICTURE TO name IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when a non-pointer is passed where a pointer parameter is declared.
    /// </summary>
    [Fact]
    public void Check_WithScalarPassedToPointerParameter_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM increment UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED SUM OF VIEW FROM target AND 1
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 1
            SUMMON increment WITH counter IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when a write through a pointer parameter uses a value of the wrong type.
    /// </summary>
    [Fact]
    public void Check_WithWrongValueTypeWrittenThroughPointerParameter_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM store UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED "text"
            MY DUTY IS DISCHARGED.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when a parameter is declared <c>GALLERY PICTURE OF NAUGHT</c>.
    /// </summary>
    [Fact]
    public void Check_WithNaughtPointeeParameter_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM bad UNDER THE TERMS OF target AS A GALLERY PICTURE OF NAUGHT
            MY DUTY IS DISCHARGED.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when the return type is declared <c>TO FIND GALLERY PICTURE OF NAUGHT</c>.
    /// </summary>
    [Fact]
    public void Check_WithNaughtPointeeReturnType_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM bad UNDER NO OBLIGATION TO FIND GALLERY PICTURE OF NAUGHT
              AND SO I FIND NAUGHT
            MY DUTY IS DISCHARGED.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method succeeds when a function returns a pointer parameter and the caller initialises a pointer of the same pointee type from the call.
    /// </summary>
    [Fact]
    public void Check_WithPointerReturnTypeBoundToMatchingPointer_Succeeds()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM same UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER TO FIND GALLERY PICTURE OF PEER
              AND SO I FIND target
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 1
            PRAY WELCOME handle AS A GALLERY PICTURE OF PEER BEING GALLERY PICTURE TO counter
            PRAY WELCOME again AS A GALLERY PICTURE OF PEER BEING SUMMON same WITH handle IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when a returned pointer's pointee type differs from the declared <c>TO FIND</c> pointee type.
    /// </summary>
    [Fact]
    public void Check_WithMismatchedPointeeTypeReturn_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM wrong UNDER THE TERMS OF target AS A GALLERY PICTURE OF YARN TO FIND GALLERY PICTURE OF PEER
              AND SO I FIND target
            MY DUTY IS DISCHARGED.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports an error when the result of a <c>SUMMON</c> returning one pointee type initialises a pointer of another.
    /// </summary>
    [Fact]
    public void Check_WithPointerReturnBoundToMismatchedPointer_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM same UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER TO FIND GALLERY PICTURE OF PEER
              AND SO I FIND target
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 1
            PRAY WELCOME handle AS A GALLERY PICTURE OF PEER BEING GALLERY PICTURE TO counter
            PRAY WELCOME wrong AS A GALLERY PICTURE OF YARN BEING SUMMON same WITH handle IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method resolves overloads that differ only in the pointee type of a pointer parameter.
    /// </summary>
    [Fact]
    public void Check_WithOverloadsDifferingOnlyInPointeeType_ResolvesByPointeeType()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER TO FIND YARN
              AND SO I FIND "number"
            MY DUTY IS DISCHARGED.

            IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF target AS A GALLERY PICTURE OF FATHOM TO FIND YARN
              AND SO I FIND "fraction"
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 1
            PRAY WELCOME ratio AS A FATHOM BEING 1.5
            PRAY WELCOME first AS A YARN BEING SUMMON describe WITH GALLERY PICTURE TO counter IF YOU PLEASE.
            PRAY WELCOME second AS A YARN BEING SUMMON describe WITH GALLERY PICTURE TO ratio IF YOU PLEASE.
            FINALE.
            """);

        result.Success.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="TopsyTurvyTypeChecker.Check"/> method reports a duplicate declaration for two functions with the same name and the same pointer parameter pointee type.
    /// </summary>
    [Fact]
    public void Check_WithDuplicatePointerParameterSignatures_ReportsError()
    {
        TypeCheckResult result = this.Check("""
            HARK! "Test"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
            MY DUTY IS DISCHARGED.

            IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF other AS A GALLERY PICTURE OF PEER
            MY DUTY IS DISCHARGED.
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
