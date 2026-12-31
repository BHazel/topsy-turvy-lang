using Blazor.Diagrams;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.WebEditor.Visual;

namespace BWHazel.TopsyTurvy.WebEditor.Tests.Visual;

/// <summary>
/// Try-catch and throw tests for the <see cref="VisualGraphBuilder"/> class.
/// </summary>
public class VisualGraphBuilderExceptionTests : VisualGraphBuilderTestBase
{
    /// <summary>
    /// Tests that a try-catch subtitle shows the caught value name.
    /// </summary>
    [Fact]
    public void Build_WithTryCatch_SubtitleShowsCaughtValueName()
    {
        TryCatchNode tryCatch = new()
        {
            TryBlock = [],
            CatchBlock = [],
            CaughtValueName = "err",
            Span = PlaceholderSpan,
        };

        BlazorDiagram diagram = Build(WrapInProgram(tryCatch));

        Node(diagram, "TryCatchOpener").Subtitle.ShouldBe("catch: err");
    }

    /// <summary>
    /// Tests that a try-catch creates a Branch Out port and header for each clause.
    /// </summary>
    [Fact]
    public void Build_WithTryCatch_CreatesBranchesWithHeaders()
    {
        TryCatchNode tryCatch = new()
        {
            TryBlock = [],
            CatchBlock = [],
            CaughtValueName = "err",
            FinallyBlock = [],
            Span = PlaceholderSpan,
        };

        BlazorDiagram diagram = Build(WrapInProgram(tryCatch));

        TopsyTurvyVisualNodeModel opener = Node(diagram, "TryCatchOpener");
        Port(opener, "Try", VisualPortRole.BranchOut).ShouldNotBeNull();
        Port(opener, "Catch", VisualPortRole.BranchOut).ShouldNotBeNull();
        Port(opener, "Finally", VisualPortRole.BranchOut).ShouldNotBeNull();
        Node(diagram, "TryCatchTryBranch").Title.ShouldBe("WITH THE GREATEST RESPECT,");
        Node(diagram, "TryCatchCatchBranch").Title.ShouldBe("MODIFIED RAPTURE,");
        Node(diagram, "TryCatchFinallyBranch").Title.ShouldBe("DONT GO,");
    }

    /// <summary>
    /// Tests that a throw statement wires its Value expression to a "Value" Data In port.
    /// </summary>
    [Fact]
    public void Build_WithThrow_WiresValuePort()
    {
        ThrowNode statement = new() { Value = IntegerLiteral(1), Span = PlaceholderSpan };

        BlazorDiagram diagram = Build(WrapInProgram(statement));

        IsLinked(Port(Node(diagram, "ThrowNode"), "Value", VisualPortRole.DataIn)).ShouldBeTrue();
    }
}
