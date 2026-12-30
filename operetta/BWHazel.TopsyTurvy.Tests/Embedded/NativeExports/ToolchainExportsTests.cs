using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using BWHazel.TopsyTurvy.Embedded.Analysis;
using BWHazel.TopsyTurvy.Embedded.NativeExports;
using BWHazel.TopsyTurvy.Embedded.NativeInterop;

namespace BWHazel.TopsyTurvy.Tests.Embedded.NativeExports;

/// <summary>
/// Tests for the <see cref="ToolchainExports"/> class.
/// </summary>
/// <remarks>
/// Every export is <see cref="System.Runtime.InteropServices.UnmanagedCallersOnlyAttribute"/>-annotated, so
/// the C# compiler forbids calling them directly even from in-process test code.  A function
/// pointer must be obtained via <c>&amp;ToolchainExports.Method</c> and invoked through that, exactly as a
/// native caller would resolve the exported symbol.  All pointer marshalling is isolated in the private
/// static helper methods below, so the <c>[Fact]</c> test bodies themselves only ever deal in plain
/// managed types.
/// </remarks>
[Collection(nameof(TestCallbackCapture))]
public class ToolchainExportsTests
{
    /// <summary>
    /// Tests that <see cref="ToolchainExports.ApiVersion"/> returns the frozen contract version.
    /// </summary>
    [Fact]
    public void ApiVersion_WhenCalled_ReturnsTwo()
    {
        int version = ApiVersion();

        version.ShouldBe(2);
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.CreateSession"/> followed by <see cref="ToolchainExports.DestroySession"/> does not throw.
    /// </summary>
    [Fact]
    public void CreateSession_ThenDestroySession_DoesNotThrow()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        session.ShouldNotBe(0);
        Should.NotThrow(() => NativeExportsTestSupport.DestroySession(session));
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.DestroySession"/> given an invalid or already-destroyed handle does not throw.
    /// </summary>
    [Fact]
    public void DestroySession_WithInvalidOrDoubleDestroyedHandle_DoesNotThrow()
    {
        nint session = NativeExportsTestSupport.CreateSession();
        NativeExportsTestSupport.DestroySession(session);

        Should.NotThrow(() => NativeExportsTestSupport.DestroySession(session));
        Should.NotThrow(() => NativeExportsTestSupport.DestroySession(0));
        Should.NotThrow(() => NativeExportsTestSupport.DestroySession(12345));
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.AnalyseSource"/> reports success with no diagnostics for a valid programme.
    /// </summary>
    [Fact]
    public void AnalyseSource_WithValidProgram_ReturnsSuccessWithNoDiagnostics()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            AnalysisResult result = Analyse(session, "HARK! \"Test\"\n\nFINALE.\n");

            result.Success.ShouldBeTrue();
            result.Diagnostics.ShouldBeEmpty();
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.AnalyseSource"/> reports a diagnostic with a positive line and column for an unterminated string literal.
    /// </summary>
    [Fact]
    public void AnalyseSource_WithUnterminatedStringLiteral_ReturnsDiagnosticWithLineAndColumn()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            AnalysisResult result = Analyse(session, "HARK! \"Test\"\n\nBEHOLD \"unterminated\n\nFINALE.\n");

            result.Success.ShouldBeFalse();
            result.Diagnostics.ShouldNotBeEmpty();
            result.Diagnostics[0].Severity.ShouldBe("Error");
            result.Diagnostics[0].StartLine.ShouldBeGreaterThan(0);
            result.Diagnostics[0].StartColumn.ShouldBeGreaterThan(0);
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.AnalyseSource"/> tracks a surrogate-pair emoji in a <c>YARN</c> literal as
    /// two UTF-16 code units, reporting the same diagnostic position as an equal-length ASCII stand-in.
    /// </summary>
    [Fact]
    public void AnalyseSource_WithSurrogatePairInYarnLiteral_TracksColumnAsTwoUtf16CodeUnits()
    {
        nint asciiSession = NativeExportsTestSupport.CreateSession();
        nint emojiSession = NativeExportsTestSupport.CreateSession();

        try
        {
            AnalysisResult asciiResult = Analyse(asciiSession, "HARK! \"Test\"\n\nBEHOLD \"xx unterminated\n\nFINALE.\n");
            AnalysisResult emojiResult = Analyse(emojiSession, "HARK! \"Test\"\n\nBEHOLD \"\U0001F3AD unterminated\n\nFINALE.\n");

            emojiResult.Success.ShouldBeFalse();
            emojiResult.Diagnostics.Count.ShouldBe(asciiResult.Diagnostics.Count);
            emojiResult.Diagnostics[0].StartLine.ShouldBe(asciiResult.Diagnostics[0].StartLine);
            emojiResult.Diagnostics[0].StartColumn.ShouldBe(asciiResult.Diagnostics[0].StartColumn);
            emojiResult.Diagnostics[0].EndLine.ShouldBe(asciiResult.Diagnostics[0].EndLine);
            emojiResult.Diagnostics[0].EndColumn.ShouldBe(asciiResult.Diagnostics[0].EndColumn);
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(asciiSession);
            NativeExportsTestSupport.DestroySession(emojiSession);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetHover"/> returns Markdown content for a symbol at the requested position.
    /// </summary>
    [Fact]
    public void GetHover_WithSymbolAtPosition_ReturnsMarkdownContent()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            HoverResult result = Hover(session, "HARK! \"Test\"\n\nPRAY WELCOME AllLords AS A PEER BEING 5\n\nFINALE.\n", 2, 15);

            result.Found.ShouldBeTrue();
            result.MarkdownContent.ShouldNotBeNull();
            result.MarkdownContent.ShouldContain("AllLords");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetCompletions"/> offers keyword candidates at the start of an empty document.
    /// </summary>
    [Fact]
    public void GetCompletions_WithEmptyPhraseAtStartOfDocument_ReturnsKeywordCandidates()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            CompletionResult result = Complete(session, "HARK! \"Test\"\n\nFINALE.\n", 0, 0);

            result.Items.ShouldContain(item => item.Label == "HARK!" && item.Kind == "Keyword");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetCompletions"/> filters keyword items to a multi-word namespace keyword when its own first words are typed as the whole phrase.
    /// </summary>
    [Fact]
    public void GetCompletions_WithPartialRecogniseKeywordTyped_FiltersKeywordListToMatches()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            CompletionResult result = Complete(session, "HARK! \"Test\"\nTHE CURTAIN RISES.\nPRAY REC\nFINALE.\n", 2, 8);

            result.Items.ShouldContain(item => item.Label == "PRAY RECOGNISE");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetCompletions"/> filters keyword items to <c>WITH DISTRICT</c> and not the shorter, pre-existing bare <c>WITH</c> keyword.
    /// </summary>
    [Fact]
    public void GetCompletions_WithPartialWithDistrictKeywordTyped_FiltersKeywordListToMatches()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            CompletionResult result = Complete(session, "HARK! \"Test\"\nTHE CURTAIN RISES.\nWITH DI\nFINALE.\n", 2, 7);

            result.Items.ShouldContain(item => item.Label == "WITH DISTRICT");
            result.Items.ShouldNotContain(item => item.Label == "WITH");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.FormatSource"/> normalises keyword casing to the canonical uppercase form.
    /// </summary>
    [Fact]
    public void FormatSource_WithLowercaseKeywords_ReturnsCanonicalCase()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            string formatted = Format(session, "hark! \"Test\"\n\nfinale.\n");

            formatted.ShouldContain("HARK!");
            formatted.ShouldContain("FINALE.");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetTokens"/> reports a single "comment" token spanning multiple lines for a block comment, including one left unterminated at end-of-source.
    /// </summary>
    [Fact]
    public void GetTokens_WithBlockComment_ReturnsSingleTokenSpanningMultipleLines()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            TokenResult terminated = Tokens(session, "HARK! \"Test\"\n\n(ASIDE, AT SOME LENGTH:\nspans several\nlines\nEND OF ASIDE.)\n\nFINALE.\n");
            TokenInfo terminatedComment = terminated.Tokens.Where(token => token.Category == "comment").ShouldHaveSingleItem();
            terminatedComment.StartLine.ShouldNotBe(terminatedComment.EndLine);

            TokenResult unterminated = Tokens(session, "HARK! \"Test\"\n\n(ASIDE, AT SOME LENGTH:\nnever closed\n");
            TokenInfo unterminatedComment = unterminated.Tokens.Where(token => token.Category == "comment").ShouldHaveSingleItem();
            unterminatedComment.StartLine.ShouldNotBe(unterminatedComment.EndLine);
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetTokens"/> categorises a string literal, a keyword phrase, a
    /// type keyword, <c>THE PROPS</c> and a plain identifier correctly.
    /// </summary>
    [Fact]
    public void GetTokens_WithMixedSource_CategorisesEachTokenKind()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            const string source =
                "HARK! \"Test\"\n\nPRINCIPALS\nPRAY WELCOME peerVariable AS A PEER BEING 1\nTHE CURTAIN RISES.\n\nBEHOLD THE PROPS\n\nFINALE.\n";
            TokenResult result = Tokens(session, source);

            result.Tokens.ShouldContain(token => token.Category == "string");
            result.Tokens.ShouldContain(token => token.Category == "keyword");
            result.Tokens.ShouldContain(token => token.Category == "type");
            result.Tokens.ShouldContain(token => token.Category == "variable");
            result.Tokens.ShouldContain(token => token.Category == "identifier");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.ExecuteProgramme"/> invokes the registered output callback for a <c>BEHOLD</c> statement.
    /// </summary>
    [Fact]
    public void ExecuteProgramme_WithBeholdStatement_InvokesOutputCallback()
    {
        TestCallbackCapture.Reset();
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            int status = Execute(session, "HARK! \"Test\"\n\nBEHOLD \"Hello\"\n\nFINALE.\n");

            status.ShouldBe(0);
            TestCallbackCapture.OutputLines.ShouldContain("Hello");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that a programme with array and pointer parameters analyses, executes and hovers through the native exports.
    /// </summary>
    [Fact]
    public void ExecuteProgramme_WithArrayAndPointerParameters_ProducesExpectedOutput()
    {
        TestCallbackCapture.Reset();
        nint session = NativeExportsTestSupport.CreateSession();
        string source = """
            HARK! "Arrays and Pointers"

            PRINCIPALS
            THE CURTAIN RISES.

            IT IS MY DUTY TO PERFORM exchange UNDER THE TERMS OF left AS A GALLERY PICTURE OF PEER AND right AS A GALLERY PICTURE OF PEER
              PRAY WELCOME held AS A PEER BEING VIEW FROM left
              VIEW FROM left IS APPOINTED VIEW FROM right
              VIEW FROM right IS APPOINTED held
            MY DUTY IS DISCHARGED.

            IT IS MY DUTY TO PERFORM total UNDER THE TERMS OF scores AS A LITTLE LIST OF PEER TO FIND PEER
              PRAY WELCOME sum AS A PEER BEING 0
              PRAY WELCOME position AS A PEER BEING 1
              BY A LEGAL FICTION ASCENDING position UNTIL ALIKE position AND SUM OF RECKONING OF scores AND 1
                sum IS APPOINTED SUM OF sum AND VICTIM position ON scores
              THE TERM EXPIRES.
              AND SO I FIND sum
            MY DUTY IS DISCHARGED.

            PRAY WELCOME Alpha AS A PEER BEING 1
            PRAY WELCOME Beta AS A PEER BEING 2
            SUMMON exchange WITH GALLERY PICTURE TO Alpha AND GALLERY PICTURE TO Beta IF YOU PLEASE.
            BEHOLD Alpha
            BEHOLD Beta

            PRAY WELCOME Scores AS A LITTLE LIST OF PEER BEING 10 AND 20 AND 30 IF YOU PLEASE.
            BEHOLD SUMMON total WITH Scores IF YOU PLEASE.

            FINALE.
            """;

        try
        {
            AnalysisResult analysis = Analyse(session, source);
            int status = Execute(session, source);
            string[] lines = source.ReplaceLineEndings("\n").Split('\n');
            int line = Array.FindIndex(lines, text => text.StartsWith("SUMMON exchange", StringComparison.Ordinal));
            HoverResult hover = Hover(session, source, line, "SUMMON ".Length);

            analysis.Diagnostics.ShouldBeEmpty();
            status.ShouldBe(0);
            TestCallbackCapture.OutputLines.ShouldBe(["2", "1", "60"]);
            hover.MarkdownContent.ShouldNotBeNull().ShouldContain("GALLERY PICTURE OF PEER");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.ExecuteProgramme"/> declares <c>THE PROPS</c> from the arguments passed in <c>args_json_utf8</c>.
    /// </summary>
    [Fact]
    public void ExecuteProgramme_WithArguments_DeclaresThePropsFromArguments()
    {
        TestCallbackCapture.Reset();
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            int status = Execute(session, "HARK! \"Test\"\n\nBEHOLD VICTIM 1 ON THE PROPS\n\nFINALE.\n", ["first-argument"]);

            status.ShouldBe(0);
            TestCallbackCapture.OutputLines.ShouldContain("first-argument");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.ExecuteProgramme"/> can run the same session declarations twice without an "already declared" runtime error.
    /// </summary>
    [Fact]
    public void ExecuteProgramme_CalledTwiceOnSameSession_DoesNotThrowAlreadyDeclared()
    {
        TestCallbackCapture.Reset();
        nint session = NativeExportsTestSupport.CreateSession();
        string source = "HARK! \"Test\"\n\nPRINCIPALS\nPRAY WELCOME count AS A PEER BEING 0\nTHE CURTAIN RISES.\n\nBEHOLD count\n\nFINALE.\n";

        try
        {
            int firstStatus = Execute(session, source);
            int secondStatus = Execute(session, source);

            firstStatus.ShouldBe(0);
            secondStatus.ShouldBe(0);
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.CancelExecution"/> stops a running infinite loop and that
    /// <see cref="ToolchainExports.GetLastError"/> then reports the cancellation.
    /// </summary>
    [Fact]
    public async Task CancelExecution_WithRunningInfiniteLoop_StopsExecutionAndRecordsError()
    {
        TestCallbackCapture.Reset();
        nint session = NativeExportsTestSupport.CreateSession();
        string source = "HARK! \"Test\"\n\nBY A LEGAL FICTION\n  BEHOLD \"loop\"\nTHE TERM EXPIRES.\n\nFINALE.\n";

        try
        {
            Task<int> executeTask = Task.Run(() => Execute(session, source));

            await Task.Delay(50);
            Cancel(session);

            int status = await executeTask;
            status.ShouldBe(4);

            string? errorMessage = LastError(session);
            errorMessage.ShouldNotBeNullOrEmpty();
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that <see cref="ToolchainExports.GetLastError"/> returns no message for a session with no recorded error.
    /// </summary>
    [Fact]
    public void GetLastError_WithNoRecordedError_ReturnsNull()
    {
        nint session = NativeExportsTestSupport.CreateSession();

        try
        {
            string? errorMessage = LastError(session);

            errorMessage.ShouldBeNull();
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Tests that in <see cref="ToolchainExports.ExecuteProgramme"/> <c>PRAY TELL</c> falls through to the
    /// registered <c>input_line</c> callback once the pre-supplied stdin queue is empty, matching
    /// the <see cref="BufferedNativeIO"/> three-step <c>ReadLine</c> chain.
    /// </summary>
    [Fact]
    public void ExecuteProgramme_WithPrayTellAndNoStdinButRegisteredInputLine_ReadsFromInputCallback()
    {
        TestCallbackCapture.Reset();
        TestCallbackCapture.SetInputLineResult("callback-supplied line");
        nint session = NativeExportsTestSupport.CreateSession();
        string source = "HARK! \"Test\"\n\nPRINCIPALS\nPRAY WELCOME Line AS A YARN\nTHE CURTAIN RISES.\n\nPRAY TELL Line\nBEHOLD Line\n\nFINALE.\n";

        try
        {
            int status = Execute(session, source);

            status.ShouldBe(0);
            TestCallbackCapture.OutputLines.ShouldContain("callback-supplied line");
        }
        finally
        {
            NativeExportsTestSupport.DestroySession(session);
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.AnalyseSource"/> and deserialises its result.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <returns>The deserialised <see cref="AnalysisResult"/>.</returns>
    private static unsafe AnalysisResult Analyse(nint session, string source)
    {
        delegate* unmanaged<nint, byte*, byte*> analyseSource = &ToolchainExports.AnalyseSource;

        nint sourcePointer = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            byte* resultPointer = analyseSource(session, (byte*)sourcePointer);
            string analysisResultJson = Marshal.PtrToStringUTF8((nint)resultPointer) ?? "{}";
            NativeExportsTestSupport.FreeBuffer(resultPointer);
            return JsonSerializer.Deserialize(analysisResultJson, EmbeddedJsonContext.Default.AnalysisResult)!;
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePointer);
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.GetHover"/> and deserialises its result.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <param name="line">The 0-indexed line number.</param>
    /// <param name="column">The 0-indexed column number.</param>
    /// <returns>The deserialised <see cref="HoverResult"/>.</returns>
    private static unsafe HoverResult Hover(nint session, string source, int line, int column)
    {
        delegate* unmanaged<nint, byte*, int, int, byte*> getHover = &ToolchainExports.GetHover;

        nint sourcePointer = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            byte* resultPointer = getHover(session, (byte*)sourcePointer, line, column);
            string hoverResultJson = Marshal.PtrToStringUTF8((nint)resultPointer) ?? "{}";
            NativeExportsTestSupport.FreeBuffer(resultPointer);
            return JsonSerializer.Deserialize(hoverResultJson, EmbeddedJsonContext.Default.HoverResult)!;
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePointer);
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.GetCompletions"/> and deserialises its result.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <param name="line">The 0-indexed line number.</param>
    /// <param name="column">The 0-indexed column number.</param>
    /// <returns>The deserialised <see cref="CompletionResult"/>.</returns>
    private static unsafe CompletionResult Complete(nint session, string source, int line, int column)
    {
        delegate* unmanaged<nint, byte*, int, int, byte*> getCompletions = &ToolchainExports.GetCompletions;

        nint sourcePointer = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            byte* resultPointer = getCompletions(session, (byte*)sourcePointer, line, column);
            string completionResultJson = Marshal.PtrToStringUTF8((nint)resultPointer) ?? "{}";
            NativeExportsTestSupport.FreeBuffer(resultPointer);
            return JsonSerializer.Deserialize(completionResultJson, EmbeddedJsonContext.Default.CompletionResult)!;
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePointer);
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.GetTokens"/>.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <returns>The decoded <see cref="TokenResult"/>.</returns>
    private static unsafe TokenResult Tokens(nint session, string source)
    {
        delegate* unmanaged<nint, byte*, byte*> getTokens = &ToolchainExports.GetTokens;

        nint sourcePointer = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            byte* resultPointer = getTokens(session, (byte*)sourcePointer);
            string tokenResultJson = Marshal.PtrToStringUTF8((nint)resultPointer) ?? "{}";
            NativeExportsTestSupport.FreeBuffer(resultPointer);
            return JsonSerializer.Deserialize(tokenResultJson, EmbeddedJsonContext.Default.TokenResult)!;
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePointer);
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.FormatSource"/>.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <returns>The formatted source text.</returns>
    private static unsafe string Format(nint session, string source)
    {
        delegate* unmanaged<nint, byte*, byte*> formatSource = &ToolchainExports.FormatSource;

        nint sourcePointer = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            byte* resultPointer = formatSource(session, (byte*)sourcePointer);
            string formattedSource = Marshal.PtrToStringUTF8((nint)resultPointer) ?? string.Empty;
            NativeExportsTestSupport.FreeBuffer(resultPointer);
            return formattedSource;
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePointer);
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.ExecuteProgramme"/> with no arguments or pre-seeded input.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <returns>The execution status code.</returns>
    private static unsafe int Execute(nint session, string source) => Execute(session, source, arguments: null);

    /// <summary>
    /// Calls <see cref="ToolchainExports.ExecuteProgramme"/> with a JSON-encoded <c>THE PROPS</c> argument array.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <param name="source">The Topsy Turvy source text.</param>
    /// <param name="arguments">The arguments exposed as <c>THE PROPS</c>, or <c>null</c> for none.</param>
    /// <returns>The execution status code.</returns>
    private static unsafe int Execute(nint session, string source, string[]? arguments)
    {
        delegate* unmanaged<nint, byte*, byte*, byte*, int> executeProgramme = &ToolchainExports.ExecuteProgramme;

        nint sourcePointer = Marshal.StringToCoTaskMemUTF8(source);
        nint argumentsPointer = arguments is null
            ? 0
            : Marshal.StringToCoTaskMemUTF8(JsonSerializer.Serialize(arguments));
        try
        {
            return executeProgramme(session, (byte*)sourcePointer, (byte*)argumentsPointer, null);
        }
        finally
        {
            Marshal.FreeCoTaskMem(sourcePointer);
            if (argumentsPointer != 0)
            {
                Marshal.FreeCoTaskMem(argumentsPointer);
            }
        }
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.CancelExecution"/>.
    /// </summary>
    /// <param name="session">The session handle.</param>
    private static unsafe void Cancel(nint session)
    {
        delegate* unmanaged<nint, void> cancelExecution = &ToolchainExports.CancelExecution;
        cancelExecution(session);
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.GetLastError"/>.
    /// </summary>
    /// <param name="session">The session handle.</param>
    /// <returns>The last recorded error message, or <c>null</c> if none was recorded.</returns>
    private static unsafe string? LastError(nint session)
    {
        delegate* unmanaged<nint, byte*> getLastError = &ToolchainExports.GetLastError;

        byte* errorPointer = getLastError(session);
        if (errorPointer is null)
        {
            return null;
        }

        string message = Marshal.PtrToStringUTF8((nint)errorPointer) ?? string.Empty;
        NativeExportsTestSupport.FreeBuffer(errorPointer);
        return message;
    }

    /// <summary>
    /// Calls <see cref="ToolchainExports.ApiVersion"/>.
    /// </summary>
    /// <returns>The native export contract version.</returns>
    private static unsafe int ApiVersion()
    {
        delegate* unmanaged<int> apiVersion = &ToolchainExports.ApiVersion;
        return apiVersion();
    }
}
