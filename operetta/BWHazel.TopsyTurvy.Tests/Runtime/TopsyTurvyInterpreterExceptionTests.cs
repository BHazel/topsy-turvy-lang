using System;
using System.Collections.Generic;
using System.Threading;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Runtime;

namespace BWHazel.TopsyTurvy.Tests.Runtime;

/// <summary>
/// Exception and error handling tests for the <see cref="Interpreter"/> class.
/// </summary>
public class TopsyTurvyInterpreterExceptionTests : TopsyTurvyInterpreterTestBase
{
    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method correctly executes a try-catch block and handles exceptions.
    /// </summary>
    [Fact]
    public void Execute_WithCaughtException_ExecutesCatchBlock()
    {
        string source = """
            HARK! "Exception"
            PRINCIPALS
              PRAY WELCOME result AS A YARN BEING "none"
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM risky UNDER NO OBLIGATION
              A HIDEOUS CURSE ON "catastrophe"
            MY DUTY IS DISCHARGED.
            WITH THE GREATEST RESPECT,
              SUMMON risky WITH NOTHING IF YOU PLEASE.
              result IS APPOINTED "success"
            MODIFIED RAPTURE, Err
              result IS APPOINTED Err
            THAT CONCLUDES THE MATTER.
            BEHOLD result
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("catastrophe");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method completes the try block when no exception is thrown in a try-catch.
    /// </summary>
    [Fact]
    public void Execute_WithTryCatchAndNoException_CompletesTryBlock()
    {
        string source = """
            HARK! "Try Success"
            PRINCIPALS
              PRAY WELCOME result AS A YARN BEING "none"
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM safe UNDER NO OBLIGATION
              AND SO I FIND "ok"
            MY DUTY IS DISCHARGED.
            WITH THE GREATEST RESPECT,
              SUMMON safe WITH NOTHING IF YOU PLEASE.
              result IS APPOINTED "ok"
            MODIFIED RAPTURE, Dummy
              result IS APPOINTED "error"
            THAT CONCLUDES THE MATTER.
            BEHOLD result
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("ok");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when an unhandled exception is thrown.
    /// </summary>
    [Fact]
    public void Execute_WithUncaughtThrow_ReturnsErrorDiagnostic()
    {
        string source = """
            HARK! "Uncaught Exception"
            PRINCIPALS
            THE CURTAIN RISES.
            A HIDEOUS CURSE ON "something went wrong"
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when the cancellation token is cancelled.
    /// </summary>
    [Fact]
    public void Execute_WithCancelledToken_ReturnsTimeoutDiagnostic()
    {
        string source = """
            HARK! "Infinite"
            PRINCIPALS
              PRAY WELCOME x AS A PEER BEING 0
            THE CURTAIN RISES.
            BY A LEGAL FICTION
              x IS APPOINTED SUM OF x AND 1
            THE TERM EXPIRES.
            FINALE.
            """;

        using CancellationTokenSource cancellationTokenSource = new();
        cancellationTokenSource.Cancel();
        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, cancellationTokenSource.Token);

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method makes the caught value accessible via the bound name inside MODIFIED RAPTURE.
    /// </summary>
    [Fact]
    public void Execute_TryCatch_WithCaughtBinding_NameAccessibleInBlock()
    {
        string source = """
            HARK! "Catch Binding"
            PRINCIPALS
              PRAY WELCOME result AS A YARN BEING "none"
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM boom UNDER NO OBLIGATION
              A HIDEOUS CURSE ON "calamity"
            MY DUTY IS DISCHARGED.
            WITH THE GREATEST RESPECT,
              SUMMON boom WITH NOTHING IF YOU PLEASE.
              result IS APPOINTED "ok"
            MODIFIED RAPTURE, Grievance
              result IS APPOINTED Grievance
            THAT CONCLUDES THE MATTER.
            BEHOLD result
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("calamity");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method does not expose the caught binding name outside the MODIFIED RAPTURE block.
    /// </summary>
    [Fact]
    public void Execute_TryCatch_WithCaughtBinding_NameNotAccessibleOutsideBlock()
    {
        string source = """
            HARK! "Catch Binding Scope"
            PRINCIPALS
              PRAY WELCOME result AS A YARN BEING "none"
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM boom UNDER NO OBLIGATION
              A HIDEOUS CURSE ON "calamity"
            MY DUTY IS DISCHARGED.
            WITH THE GREATEST RESPECT,
              SUMMON boom WITH NOTHING IF YOU PLEASE.
              result IS APPOINTED "ok"
            MODIFIED RAPTURE, Grievance
              result IS APPOINTED Grievance
            THAT CONCLUDES THE MATTER.
            BEHOLD Grievance
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when the max duration elapses.
    /// </summary>
    [Fact]
    public void Execute_WithElapsedMaxDuration_ReturnsTimeoutDiagnostic()
    {
        string source = """
            HARK! "Infinite"
            PRINCIPALS
              PRAY WELCOME x AS A PEER BEING 0
            THE CURTAIN RISES.
            BY A LEGAL FICTION
              x IS APPOINTED SUM OF x AND 1
            THE TERM EXPIRES.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();
        
        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(TimeSpan.FromMilliseconds(1), null, null));

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method runs the finally block however the try block is left.
    /// </summary>
    /// <param name="body">The source of the try block and any catch clause.</param>
    /// <param name="hasErrors">Whether an error diagnostic is expected.</param>
    [Theory]
    [InlineData("  BEHOLD \"try\"", false)]
    [InlineData("  A HIDEOUS CURSE ON \"oops\"\nMODIFIED RAPTURE, Err", false)]
    [InlineData("  A HIDEOUS CURSE ON \"oops\"", true)]
    [InlineData("  BEHOLD QUOTIENT OF 1 AND 0", true)]
    [InlineData("  BEHOLD QUOTIENT OF 1 AND 0\nMODIFIED RAPTURE, Err", true)]
    public void Execute_TryFinally_AlwaysRunsFinallyBlock(string body, bool hasErrors)
    {
        string source = $"HARK! \"T\"\nWITH THE GREATEST RESPECT,\n{body}\nDONT GO,\n  BEHOLD \"finally\"\nTHAT CONCLUDES THE MATTER.\nFINALE.";
        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBe(hasErrors);
        output.ShouldContain("finally");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method runs the finally block when a function returns from the try block.
    /// </summary>
    [Fact]
    public void Execute_TryFinally_WithReturnInTryBlock_RunsFinallyBlock()
    {
        string source = """
            HARK! "Return"
            IT IS MY DUTY TO PERFORM verdict UNDER NO OBLIGATION TO FIND YARN
              WITH THE GREATEST RESPECT,
                AND SO I FIND "guilty"
              DONT GO,
                BEHOLD "finally"
              THAT CONCLUDES THE MATTER.
              AND SO I FIND "unreached"
            MY DUTY IS DISCHARGED.
            BEHOLD SUMMON verdict WITH NOTHING IF YOU PLEASE.
            FINALE.
            """;
        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["finally", "guilty"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method runs the finally block when a loop jump leaves the try block.
    /// </summary>
    /// <param name="jump">The jump statement.</param>
    /// <param name="expectedRuns">The number of times the finally block is expected to run.</param>
    [Theory]
    [InlineData("THAT WILL DO.", 1)]
    [InlineData("ONCE MORE.", 3)]
    public void Execute_TryFinally_WithLoopJumpInTryBlock_RunsFinallyBlock(string jump, int expectedRuns)
    {
        string source = $"""
            HARK! "Jump"
            PRAY WELCOME count AS A PEER BEING 0
            BY A LEGAL FICTION KNOWN AS counting ASCENDING count BY 1 UNTIL ALIKE count AND 3
              WITH THE GREATEST RESPECT,
                {jump}
              DONT GO,
                BEHOLD "finally"
              THAT CONCLUDES THE MATTER.
            THE TERM EXPIRES.
            FINALE.
            """;
        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.Count.ShouldBe(expectedRuns);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method passes an exception to the enclosing block when there is no catch clause.
    /// </summary>
    [Fact]
    public void Execute_TryFinally_WithoutCatch_PropagatesToEnclosingBlock()
    {
        string source = """
            HARK! "Propagate"
            WITH THE GREATEST RESPECT,
              WITH THE GREATEST RESPECT,
                A HIDEOUS CURSE ON "inner"
              DONT GO,
                BEHOLD "finally"
              THAT CONCLUDES THE MATTER.
            MODIFIED RAPTURE, Err
              BEHOLD Err
            THAT CONCLUDES THE MATTER.
            FINALE.
            """;
        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["finally", "inner"]);
    }
}
