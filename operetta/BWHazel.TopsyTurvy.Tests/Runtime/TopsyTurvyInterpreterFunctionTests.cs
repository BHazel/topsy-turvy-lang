using System.Collections.Generic;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Runtime;

namespace BWHazel.TopsyTurvy.Tests.Runtime;

/// <summary>
/// Function and import tests for the <see cref="Interpreter"/> class.
/// </summary>
public class TopsyTurvyInterpreterFunctionTests : TopsyTurvyInterpreterTestBase
{
    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method correctly executes a recursive function.
    /// </summary>
    [Fact]
    public void Execute_WithRecursiveFunction_ReturnsCorrectValue()
    {
        string source = """
            HARK! "Fibonacci"
            PRINCIPALS
              PRAY WELCOME result AS A PEER BEING 0
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM fib UNDER THE TERMS OF n AS A PEER TO FIND PEER
              SHOULD IT TRANSPIRE THAT LOWER DEGREE n AND 2
                QUITE SO.
                  AND SO I FIND 1
              SO MUCH FOR THAT.
              AND SO I FIND SUM OF SUMMON fib WITH DIFFERENCE OF n AND 1 IF YOU PLEASE. AND SUMMON fib WITH DIFFERENCE OF n AND 2 IF YOU PLEASE.
            MY DUTY IS DISCHARGED.
            result IS APPOINTED SUMMON fib WITH 6 IF YOU PLEASE.
            BEHOLD result
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("13");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when a function is called with the wrong number of arguments.
    /// </summary>
    [Fact]
    public void Execute_WithWrongArgumentCount_ReturnsErrorDiagnostic()
    {
        string source = """
            HARK! "Wrong Args"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM greet UNDER THE TERMS OF name AS A YARN
              BEHOLD name
            MY DUTY IS DISCHARGED.
            SUMMON greet WITH 1 AND 2 IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when an undefined function is called.
    /// </summary>
    [Fact]
    public void Execute_WithUndefinedFunction_ReturnsErrorDiagnostic()
    {
        string source = """
            HARK! "Undefined Function"
            PRINCIPALS
            THE CURTAIN RISES.
            SUMMON noSuchFunction WITH NOTHING IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method resolves imports via the file resolver delegate when supplied.
    /// </summary>
    [Fact]
    public void Execute_WithFileResolverImport_LoadsFunctionFromResolver()
    {
        string importedSource = """
            HARK! "Utils"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM greet UNDER THE TERMS OF name AS A YARN
              BEHOLD WOVEN OF "Hello, " AND name AND "!" IF YOU PLEASE.
            MY DUTY IS DISCHARGED.
            FINALE.
            """;

        string source = """
            HARK! "Import Test"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY ADMIT "utils.topsy"
            SUMMON greet WITH "World" IF YOU PLEASE.
            FINALE.
            """;

        Dictionary<string, string> fileSystem = new()
        {
            ["utils.topsy"] = importedSource
        };

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(null, null, name => fileSystem.GetValueOrDefault(name)));

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("Hello, World!");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when the file resolver cannot resolve an import.
    /// </summary>
    [Fact]
    public void Execute_WithUnresolvableImport_ReturnsErrorDiagnostic()
    {
        string source = """
            HARK! "Import Missing"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY ADMIT "missing.topsy"
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(null, null, _ => null));

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when a syntax error is found in an imported file.
    /// </summary>
    [Fact]
    public void Execute_WithSyntaxErrorInImport_ReturnsErrorDiagnostic()
    {
        string source = """
            HARK! "Import Syntax Error"
            PRINCIPALS
            THE CURTAIN RISES.
            PRAY ADMIT "broken.topsy"
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();
        
        DiagnosticCollection diagnostics = interpreter.Execute(
            program,
            options: new(null, null, _ => "THIS IS NOT VALID TOPSY TURVY SYNTAX AT ALL"));

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method resolves a cross-file fully-qualified SUMMON call in both the long-form and short-form syntax.
    /// </summary>
    [Fact]
    public void Execute_WithCrossFileFullyQualifiedSummon_ReturnsCorrectValue()
    {
        string importedSource = """
            HARK! "Mathematical"
            TOWN Mathematical
            IT IS MY DUTY TO PERFORM Add UNDER THE TERMS OF Num1 AS A PEER AND Num2 AS A PEER TO FIND PEER
              AND SO I FIND SUM OF Num1 AND Num2
            MY DUTY IS DISCHARGED.
            FINALE.
            """;

        string source = """
            HARK! "Main"
            PRAY ADMIT "mathematical.topsy"
            BEHOLD SUMMON Mathematical WITH DUTY Add WITH 2 AND 3 IF YOU PLEASE.
            BEHOLD SUMMON Mathematical*Add WITH 10 AND 20 IF YOU PLEASE.
            FINALE.
            """;

        Dictionary<string, string> fileSystem = new()
        {
            ["mathematical.topsy"] = importedSource
        };

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(null, null, name => fileSystem.GetValueOrDefault(name)));

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("5");
        output[1].ShouldBe("30");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method resolves a bare SUMMON call by name after PRAY RECOGNISE opens the declaring namespace.
    /// </summary>
    [Fact]
    public void Execute_WithRecogniseThenBareSummon_ReturnsCorrectValue()
    {
        string importedSource = """
            HARK! "Mathematical"
            TOWN Mathematical
            IT IS MY DUTY TO PERFORM Add UNDER THE TERMS OF Num1 AS A PEER AND Num2 AS A PEER TO FIND PEER
              AND SO I FIND SUM OF Num1 AND Num2
            MY DUTY IS DISCHARGED.
            FINALE.
            """;

        string source = """
            HARK! "Main"
            PRAY ADMIT "mathematical.topsy"
            PRAY RECOGNISE Mathematical
            BEHOLD SUMMON Add WITH 7 AND 8 IF YOU PLEASE.
            FINALE.
            """;

        Dictionary<string, string> fileSystem = new()
        {
            ["mathematical.topsy"] = importedSource
        };

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(null, null, name => fileSystem.GetValueOrDefault(name)));

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("15");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method resolves a bare SUMMON call between two functions declared in the same namespace, without requiring PRAY RECOGNISE.
    /// </summary>
    [Fact]
    public void Execute_WithSameNamespaceBareSummon_ReturnsCorrectValue()
    {
        string source = """
            HARK! "SameNamespace"
            TOWN Mathematical
            IT IS MY DUTY TO PERFORM Double UNDER THE TERMS OF N AS A PEER TO FIND PEER
              AND SO I FIND SUMMON Add WITH N AND N IF YOU PLEASE.
            MY DUTY IS DISCHARGED.
            IT IS MY DUTY TO PERFORM Add UNDER THE TERMS OF Num1 AS A PEER AND Num2 AS A PEER TO FIND PEER
              AND SO I FIND SUM OF Num1 AND Num2
            MY DUTY IS DISCHARGED.
            BEHOLD SUMMON Double WITH 21 IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output[0].ShouldBe("42");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when a bare SUMMON name matches functions in two different open namespaces.
    /// </summary>
    [Fact]
    public void Execute_WithBareSummonMatchingTwoOpenNamespaces_ReturnsErrorDiagnostic()
    {
        string fileA = """
            HARK! "A"
            TOWN Alpha
            IT IS MY DUTY TO PERFORM Greet UNDER NO OBLIGATION
              BEHOLD "Alpha"
            MY DUTY IS DISCHARGED.
            FINALE.
            """;

        string fileB = """
            HARK! "B"
            TOWN Beta
            IT IS MY DUTY TO PERFORM Greet UNDER NO OBLIGATION
              BEHOLD "Beta"
            MY DUTY IS DISCHARGED.
            FINALE.
            """;

        string source = """
            HARK! "Main"
            PRAY ADMIT "a.topsy"
            PRAY ADMIT "b.topsy"
            PRAY RECOGNISE Alpha
            PRAY RECOGNISE Beta
            SUMMON Greet WITH NOTHING IF YOU PLEASE.
            FINALE.
            """;

        Dictionary<string, string> fileSystem = new()
        {
            ["a.topsy"] = fileA,
            ["b.topsy"] = fileB
        };

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(null, null, name => fileSystem.GetValueOrDefault(name)));

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when a bare SUMMON call targets a namespaced function whose namespace has not been recognised.
    /// </summary>
    [Fact]
    public void Execute_WithBareSummonToNamespacedFunctionWithoutRecognise_ReturnsErrorDiagnostic()
    {
        string importedSource = """
            HARK! "Mathematical"
            TOWN Mathematical
            IT IS MY DUTY TO PERFORM Add UNDER THE TERMS OF Num1 AS A PEER AND Num2 AS A PEER TO FIND PEER
              AND SO I FIND SUM OF Num1 AND Num2
            MY DUTY IS DISCHARGED.
            FINALE.
            """;

        string source = """
            HARK! "Main"
            PRAY ADMIT "mathematical.topsy"
            BEHOLD SUMMON Add WITH 1 AND 2 IF YOU PLEASE.
            FINALE.
            """;

        Dictionary<string, string> fileSystem = new()
        {
            ["mathematical.topsy"] = importedSource
        };

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program, options: new(null, null, name => fileSystem.GetValueOrDefault(name)));

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns an error diagnostic when a programme declares more than one TOWN.
    /// </summary>
    [Fact]
    public void Execute_WithDuplicateNamespaceDeclaration_ReturnsErrorDiagnostic()
    {
        string source = """
            HARK! "Duplicate"
            TOWN Alpha
            TOWN Beta
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method correctly binds an array argument to an array-typed parameter and indexes it inside the function body.
    /// </summary>
    [Fact]
    public void Execute_WithArrayParameter_IndexesArgumentCorrectly()
    {
        string source = """
            HARK! "Array Parameter"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM firstElement UNDER THE TERMS OF nums AS A LITTLE LIST OF PEER TO FIND PEER
              AND SO I FIND VICTIM 1 ON nums
            MY DUTY IS DISCHARGED.

            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 10 AND 20 AND 30 IF YOU PLEASE.
            BEHOLD SUMMON firstElement WITH numbers IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem();
        output[0].ShouldBe("10");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method correctly returns an array value constructed inside a function body.
    /// </summary>
    [Fact]
    public void Execute_WithArrayReturnType_ReturnsArrayValue()
    {
        string source = """
            HARK! "Array Return"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM makeArray UNDER NO OBLIGATION TO FIND LITTLE LIST OF PEER
              PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 1 AND 2 AND 3 IF YOU PLEASE.
              AND SO I FIND numbers
            MY DUTY IS DISCHARGED.

            BEHOLD SUMMON makeArray WITH NOTHING IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldHaveSingleItem();
        output[0].ShouldBe("[1, 2, 3]");
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method calls the overload whose array parameter element type matches the argument, even when the array is empty.
    /// </summary>
    [Fact]
    public void Execute_WithOverloadsDifferingOnlyInArrayElementType_SelectsByDeclaredElementType()
    {
        string source = """
            HARK! "Array Overloads"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF values AS A LITTLE LIST OF PEER TO FIND YARN
              AND SO I FIND "numbers"
            MY DUTY IS DISCHARGED.

            IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF values AS A LITTLE LIST OF YARN TO FIND YARN
              AND SO I FIND "words"
            MY DUTY IS DISCHARGED.

            PRAY WELCOME numbers AS A LITTLE LIST OF PEER
            PRAY WELCOME words AS A LITTLE LIST OF YARN
            BEHOLD SUMMON describe WITH numbers IF YOU PLEASE.
            BEHOLD SUMMON describe WITH words IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["numbers", "words"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method writes through a pointer parameter to the caller variable.
    /// </summary>
    [Fact]
    public void Execute_WithPointerParameter_WritesThroughToCallerVariable()
    {
        string source = """
            HARK! "Pointer Parameter"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM increment UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER
              VIEW FROM target IS APPOINTED SUM OF VIEW FROM target AND 1
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 41
            SUMMON increment WITH GALLERY PICTURE TO counter IF YOU PLEASE.
            BEHOLD counter
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["42"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method swaps two caller variables through two pointer parameters.
    /// </summary>
    [Fact]
    public void Execute_WithSwapThroughPointerParameters_SwapsCallerVariables()
    {
        string source = """
            HARK! "Swap"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM swap UNDER THE TERMS OF left AS A GALLERY PICTURE OF PEER AND right AS A GALLERY PICTURE OF PEER
              PRAY WELCOME held AS A PEER BEING VIEW FROM left
              VIEW FROM left IS APPOINTED VIEW FROM right
              VIEW FROM right IS APPOINTED held
            MY DUTY IS DISCHARGED.

            PRAY WELCOME first AS A PEER BEING 1
            PRAY WELCOME second AS A PEER BEING 2
            SUMMON swap WITH GALLERY PICTURE TO first AND GALLERY PICTURE TO second IF YOU PLEASE.
            BEHOLD first
            BEHOLD second
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["2", "1"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method reads the element a pointer parameter refers to after pointer arithmetic inside the function body.
    /// </summary>
    [Fact]
    public void Execute_WithPointerParameterIntoArray_ReadsElementAfterArithmetic()
    {
        string source = """
            HARK! "Array Pointer"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM third UNDER THE TERMS OF start AS A GALLERY PICTURE OF PEER TO FIND PEER
              start IS APPOINTED SUM OF start AND 2
              AND SO I FIND VIEW FROM start
            MY DUTY IS DISCHARGED.

            PRAY WELCOME numbers AS A LITTLE LIST OF PEER BEING 10 AND 20 AND 30 IF YOU PLEASE.
            BEHOLD SUMMON third WITH GALLERY PICTURE TO numbers IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["30"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method returns a pointer from a function that the caller can dereference.
    /// </summary>
    [Fact]
    public void Execute_WithPointerReturnType_ReturnsUsablePointer()
    {
        string source = """
            HARK! "Pointer Return"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM same UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER TO FIND GALLERY PICTURE OF PEER
              AND SO I FIND target
            MY DUTY IS DISCHARGED.

            PRAY WELCOME counter AS A PEER BEING 7
            PRAY WELCOME handle AS A GALLERY PICTURE OF PEER BEING GALLERY PICTURE TO counter
            PRAY WELCOME again AS A GALLERY PICTURE OF PEER BEING SUMMON same WITH handle IF YOU PLEASE.
            BEHOLD VIEW FROM again
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["7"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method keeps a local variable alive for as long as a pointer returned from the function refers to it.
    /// </summary>
    [Fact]
    public void Execute_WithPointerToLocalReturned_KeepsTargetAlive()
    {
        string source = """
            HARK! "Pointer To Local"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM makeLocal UNDER NO OBLIGATION TO FIND GALLERY PICTURE OF PEER
              PRAY WELCOME inner AS A PEER BEING 99
              AND SO I FIND GALLERY PICTURE TO inner
            MY DUTY IS DISCHARGED.

            PRAY WELCOME handle AS A GALLERY PICTURE OF PEER BEING SUMMON makeLocal WITH NOTHING IF YOU PLEASE.
            BEHOLD VIEW FROM handle
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["99"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method calls the overload whose pointer parameter pointee type matches the argument.
    /// </summary>
    [Fact]
    public void Execute_WithOverloadsDifferingOnlyInPointeeType_SelectsByPointeeType()
    {
        string source = """
            HARK! "Pointer Overloads"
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
            BEHOLD SUMMON describe WITH GALLERY PICTURE TO counter IF YOU PLEASE.
            BEHOLD SUMMON describe WITH GALLERY PICTURE TO ratio IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["number", "fraction"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method accepts NAUGHT as the argument for a pointer parameter and the callee sees an unassigned pointer.
    /// </summary>
    [Fact]
    public void Execute_WithNaughtPassedToPointerParameter_AcceptsUnassignedPointer()
    {
        string source = """
            HARK! "Naught Pointer"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM isNone UNDER THE TERMS OF target AS A GALLERY PICTURE OF PEER TO FIND DECREE
              AND SO I FIND ALIKE target AND NAUGHT
            MY DUTY IS DISCHARGED.

            BEHOLD SUMMON isNone WITH NAUGHT IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["VERITY"]);
    }

    /// <summary>
    /// Tests that the <see cref="Interpreter.Execute"/> method accepts NAUGHT as the argument for a YARN parameter, as the type checker already allows.
    /// </summary>
    [Fact]
    public void Execute_WithNaughtPassedToYarnParameter_AcceptsNaught()
    {
        string source = """
            HARK! "Naught Yarn"
            PRINCIPALS
            THE CURTAIN RISES.
            IT IS MY DUTY TO PERFORM show UNDER THE TERMS OF text AS A YARN
              BEHOLD "called"
            MY DUTY IS DISCHARGED.

            SUMMON show WITH NAUGHT IF YOU PLEASE.
            FINALE.
            """;

        ProgramNode program = this.parser.Parse(source);
        (Interpreter interpreter, List<string> output) = this.CreateInterpreter();

        DiagnosticCollection diagnostics = interpreter.Execute(program);

        diagnostics.HasErrors.ShouldBeFalse();
        output.ShouldBe(["called"]);
    }
}
