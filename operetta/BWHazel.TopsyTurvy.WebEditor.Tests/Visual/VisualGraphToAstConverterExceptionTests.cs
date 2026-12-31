using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.WebEditor.Visual;

namespace BWHazel.TopsyTurvy.WebEditor.Tests.Visual;

/// <summary>
/// Try-catch and throw round-trip tests for the <see cref="VisualGraphToAstConverter"/> class.
/// </summary>
public class VisualGraphToAstConverterExceptionTests : VisualGraphToAstConverterTestBase
{
    /// <summary>
    /// Tests that a try-catch round-trips with its caught value name and blocks preserved.
    /// </summary>
    [Fact]
    public void RoundTrip_TryCatch_PreservesCaughtNameAndBlocks()
    {
        TryCatchNode tryCatch = new()
        {
            TryBlock = [new PrintNode { Expression = new LiteralNode { Value = 1, Type = LiteralType.Integer, Span = PlaceholderSpan }, Span = PlaceholderSpan }],
            CatchBlock = [new PrintNode { Expression = new LiteralNode { Value = 2, Type = LiteralType.Integer, Span = PlaceholderSpan }, Span = PlaceholderSpan }],
            CaughtValueName = "err",
            Span = PlaceholderSpan,
        };

        ProgramNode reconstructed = RoundTrip(WrapInProgram(tryCatch));

        TryCatchNode result = reconstructed.Statements.OfType<TryCatchNode>().Single();
        result.CaughtValueName.ShouldBe("err");
        result.TryBlock.Count.ShouldBe(1);
        result.CatchBlock!.Count.ShouldBe(1);
    }

    /// <summary>
    /// Tests that a throw statement round-trips with its value preserved.
    /// </summary>
    [Fact]
    public void RoundTrip_Throw_PreservesValue()
    {
        ThrowNode statement = new() { Value = new LiteralNode { Value = "oops", Type = LiteralType.String, Span = PlaceholderSpan }, Span = PlaceholderSpan };

        ProgramNode reconstructed = RoundTrip(WrapInProgram(statement));

        ((LiteralNode)reconstructed.Statements.OfType<ThrowNode>().Single().Value).Value.ShouldBe("oops");
    }

    /// <summary>
    /// Tests that a try-catch node with no original AST link is reconstructed via the factory path.
    /// </summary>
    [Fact]
    public void Factory_TryCatchOpener_ReconstructsViaTryCatchFactory()
    {
        TryCatchNode tryCatch = new()
        {
            TryBlock = [new PrintNode { Expression = new LiteralNode { Value = 1, Type = LiteralType.Integer, Span = PlaceholderSpan }, Span = PlaceholderSpan }],
            CatchBlock = [],
            CaughtValueName = "err",
            Span = PlaceholderSpan,
        };

        ProgramNode reconstructed = RoundTripAsFactory(WrapInProgram(tryCatch), "TryCatchOpener");

        reconstructed.Statements.OfType<TryCatchNode>().Single().TryBlock.Count.ShouldBe(1);
    }

    /// <summary>
    /// Tests that a try-catch round-trips with the presence of each optional clause preserved, by either reconstruction path.
    /// </summary>
    /// <param name="hasCatch">Whether there is a catch clause.</param>
    /// <param name="hasFinally">Whether there is a finally clause.</param>
    /// <param name="asFactory">Whether to reconstruct through the factory path.</param>
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void RoundTrip_TryCatch_PreservesPresenceOfClauses(bool hasCatch, bool hasFinally, bool asFactory)
    {
        TryCatchNode tryCatch = new()
        {
            TryBlock = [],
            CatchBlock = hasCatch ? [] : null,
            CaughtValueName = hasCatch ? "err" : null,
            FinallyBlock = hasFinally ? [] : null,
            Span = PlaceholderSpan,
        };

        ProgramNode reconstructed = asFactory
            ? RoundTripAsFactory(WrapInProgram(tryCatch), "TryCatchOpener")
            : RoundTrip(WrapInProgram(tryCatch));

        TryCatchNode result = reconstructed.Statements.OfType<TryCatchNode>().Single();
        (result.CatchBlock is not null).ShouldBe(hasCatch);
        (result.FinallyBlock is not null).ShouldBe(hasFinally);
    }
}
