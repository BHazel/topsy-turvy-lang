using System.Collections.Generic;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Runtime;

namespace BWHazel.TopsyTurvy.Tests.Runtime;

/// <summary>
/// Declared type tests for the <see cref="Interpreter"/> class.
/// </summary>
public class TopsyTurvyInterpreterDeclaredTypeTests : TopsyTurvyInterpreterTestBase
{
    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method holds a value in the declared type of its variable.
    /// </summary>
    /// <param name="type">The declared type.</param>
    /// <param name="expression">The expression using the variable.</param>
    /// <param name="expected">The expected output.</param>
    [Theory]
    [InlineData("CHANCELLOR", "SUM OF x AND 2147483647", "2147483654")]
    [InlineData("FATHOM", "QUOTIENT OF x AND 2", "3.5")]
    [InlineData("SAUSAGE-ROLL", "SUM OF x AND 121", "-128")]
    [InlineData("PEER", "QUOTIENT OF x AND 2", "3")]
    public void Execute_WithDeclaredNumericType_KeepsThatType(string type, string expression, string expected)
    {
        string source = $$"""
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME x AS A {{type}} BEING 7
            BEHOLD {{expression}}
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe(expected);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method converts a value written to a variable, element or pointer target.
    /// </summary>
    /// <param name="statement">The statement which writes the value.</param>
    /// <param name="expression">The expression reading it back.</param>
    /// <param name="expected">The expected output.</param>
    [Theory]
    [InlineData("x IS APPOINTED 9", "QUOTIENT OF x AND 2", "4.5")]
    [InlineData("VICTIM 1 ON list IS APPOINTED 9", "QUOTIENT OF VICTIM 1 ON list AND 2", "4.5")]
    [InlineData("VIEW FROM picture IS APPOINTED 9", "QUOTIENT OF x AND 2", "4.5")]
    public void Execute_WithValueWritten_ConvertsToDeclaredType(string statement, string expression, string expected)
    {
        string source = $$"""
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME x AS A FATHOM BEING 7
            PRAY WELCOME list AS A LITTLE LIST OF FATHOM BEING 1 IF YOU PLEASE.
            PRAY WELCOME picture AS A GALLERY PICTURE OF FATHOM BEING GALLERY PICTURE TO x
            {{statement}}
            BEHOLD {{expression}}
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe(expected);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method converts arguments and return values to their declared types.
    /// </summary>
    [Fact]
    public void Execute_WithNarrowParameterAndReturn_ConvertsBoth()
    {
        string source = """
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM halve UNDER THE TERMS OF value AS A FATHOM TO FIND FATHOM
              AND SO I FIND QUOTIENT OF value AND 2
            MY DUTY IS DISCHARGED.
            BEHOLD SUMMON halve WITH 7 IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe("3.5");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method counts a loop whose variable is not a PEER.
    /// </summary>
    /// <param name="type">The type of the loop variable.</param>
    /// <param name="expected">The expected output.</param>
    [Theory]
    [InlineData("SAUSAGE-ROLL", "3")]
    [InlineData("CHANCELLOR", "3")]
    public void Execute_WithNarrowCountedLoopVariable_KeepsItsType(string type, string expected)
    {
        string source = $$"""
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME index AS A {{type}} BEING 0
            BY A LEGAL FICTION ASCENDING index UNTIL ALIKE index AND 3
            THE TERM EXPIRES.
            BEHOLD index
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe(expected);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method matches a case literal against a value of another numeric type.
    /// </summary>
    /// <param name="type">The type of the switch expression.</param>
    /// <param name="literal">The declared value and case literal.</param>
    /// <param name="expected">The expected output.</param>
    [Theory]
    [InlineData("SAUSAGE-ROLL", "3", "matched")]
    [InlineData("CHANCELLOR", "3", "matched")]
    [InlineData("FOOT", "1.5", "matched")]
    public void Execute_WithNumericSwitchOfAnotherType_MatchesCase(string type, string literal, string expected)
    {
        string source = $$"""
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME x AS A {{type}} BEING {{literal}}
            IN WHICH CAPACITY? x
              WHEN ACTING AS {{literal}}
                BEHOLD "matched"
            NOTHING COULD BE MORE SATISFACTORY.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe(expected);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method accepts any integer type as an array index.
    /// </summary>
    /// <param name="type">The type of the index.</param>
    /// <param name="expected">The expected output.</param>
    [Theory]
    [InlineData("SAUSAGE-ROLL", "20")]
    [InlineData("CHANCELLOR", "20")]
    public void Execute_WithNonPeerIndex_ReadsElement(string type, string expected)
    {
        string source = $$"""
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY WELCOME list AS A LITTLE LIST OF PEER BEING 10 AND 20 IF YOU PLEASE.
            PRAY WELCOME index AS A {{type}} BEING 2
            BEHOLD VICTIM index ON list
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe(expected);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method uses the declared type of a variable holding NAUGHT to choose an overload.
    /// </summary>
    [Fact]
    public void Execute_WithNaughtYarn_ChoosesYarnOverload()
    {
        string source = """
            HARK! "Declared Types"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM f UNDER THE TERMS OF v AS A YARN TO FIND YARN
              AND SO I FIND "YARN overload"
            MY DUTY IS DISCHARGED.
            IT IS MY DUTY TO PERFORM f UNDER THE TERMS OF v AS A LITTLE LIST OF PEER TO FIND YARN
              AND SO I FIND "LIST overload"
            MY DUTY IS DISCHARGED.
            PRAY WELCOME s AS A YARN BEING NAUGHT
            BEHOLD SUMMON f WITH s IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem().ShouldBe("YARN overload");
    }
}
