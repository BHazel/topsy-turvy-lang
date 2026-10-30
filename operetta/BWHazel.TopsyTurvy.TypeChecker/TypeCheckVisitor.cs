using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Bindings;
using BWHazel.TopsyTurvy.Parser;

namespace BWHazel.TopsyTurvy.TypeChecker;

/// <summary>
/// Two-pass AST walker that performs type-checking and populates a <see cref="SemanticModel"/>.
/// </summary>
/// <remarks>
/// <para>
/// Pass 1 collects all <see cref="FunctionDefinitionNode"/> signatures, including nested ones, before
/// any expression is type-checked.  This allows forward references where a function can be called before
/// its definition in source order.
/// </para>
/// <para>
/// Pass 2 walks every statement and expression, tracking a variable-scope stack and the current
/// function return type.  Type errors are emitted as <see cref="DiagnosticSeverity.Error"/> diagnostics.
/// Warnings, e.g. discarded return values, are <see cref="DiagnosticSeverity.Warning"/>.
/// </para>
/// <para>
/// A <see cref="LiteralType"/> alone cannot say what an array holds or what a pointer refers to, so the visitor tracks
/// that inner type separately: array element types and pointer pointee types are kept in scope-parallel stacks for
/// variables and parameters, and in the identity-keyed <see cref="expressionElementTypes"/> and
/// <see cref="expressionPointeeTypes"/> tables for expressions such as a <c>SUMMON</c> result.  Arrays and pointers are
/// then compared by exact inner type, with no numeric widening, wherever one is passed, returned or assigned.
/// </para>
/// </remarks>
internal sealed class TypeCheckVisitor
{
    /// <summary>
    /// Defines the order of numeric types for widening conversions.
    /// </summary>
    private static readonly LiteralType[] NumericWideningOrder =
    [
        LiteralType.Double,
        LiteralType.Single,
        LiteralType.UnsignedLong,
        LiteralType.Long,
        LiteralType.UnsignedInteger,
        LiteralType.Integer,
        LiteralType.UnsignedShort,
        LiteralType.Short,
        LiteralType.Byte,
        LiteralType.SignedByte,
    ];

    private static readonly FrozenSet<LiteralType> IntegerTypes = FrozenSet.ToFrozenSet(
        [
            LiteralType.Long,
            LiteralType.Integer,
            LiteralType.Short,
            LiteralType.SignedByte,
            LiteralType.UnsignedLong,
            LiteralType.UnsignedInteger,
            LiteralType.UnsignedShort,
            LiteralType.Byte
        ]);

    private static readonly FrozenSet<LiteralType> NumericTypes = FrozenSet.ToFrozenSet(
        [
            LiteralType.Long,
            LiteralType.Integer,
            LiteralType.Short,
            LiteralType.SignedByte,
            LiteralType.UnsignedLong,
            LiteralType.UnsignedInteger,
            LiteralType.UnsignedShort,
            LiteralType.Byte,
            LiteralType.Double,
            LiteralType.Single,
        ]);

    private readonly SemanticModel model = new();
    private readonly List<Diagnostic> diagnostics = [];

    /// <summary>
    /// The dot-joined namespace paths opened via <c>PRAY RECOGNISE</c> statements encountered so far
    /// in <see cref="CheckStatements"/>, used by <see cref="ResolveFunctionOverloads"/> to resolve a
    /// bare <c>SUMMON</c> name.
    /// </summary>
    private readonly HashSet<string> openNamespaces = [];

    /// <summary>
    /// The dot-joined namespace path declared by the entry programme, or <c>null</c>
    /// if it declares none.
    /// </summary>
    /// <remarks>
    /// Set once in <see cref="Visit"/> before either pass runs.  Only the entry programme own body is
    /// ever checked by <see cref="CheckStatements"/>.  Imported files contribute signatures only, their
    /// bodies are never themselves checked so this is a constant for the whole pass rather than a
    /// per-call-frame value.
    /// </remarks>
    private string? entryNamespace;

    /// <summary>
    /// A stack of scope frames, each mapping variable and parameter names to their declared <see cref="LiteralType"/>.
    /// </summary>
    /// <remarks>
    /// A new frame is pushed when entering any block (function body, conditional branch, loop body, try/catch block)
    /// and popped when leaving it.  Walking the stack top-to-bottom replicates the language scope-chain lookup:
    /// innermost scope wins, outermost checked last.
    /// </remarks>
    private readonly Stack<Dictionary<string, LiteralType>> scopeStack = new();

    /// <summary>
    /// A parallel stack to <see cref="scopeStack"/>, tracking the declared element type of each array variable
    /// in the current scope chain.
    /// </summary>
    /// <remarks>
    /// Array variables are recorded as <see cref="LiteralType.Array"/> in <see cref="scopeStack"/>, which carries no
    /// element-type information.  This companion stack stores the element type separately so that array element
    /// assignment (<see cref="CheckArrayElementAssignment"/>) and array index expressions (<see cref="InferArrayIndex"/>)
    /// can verify type compatibility.  It is kept in sync with <see cref="scopeStack"/> by <see cref="PushScope"/>
    /// and <see cref="PopScope"/>.
    /// </remarks>
    private readonly Stack<Dictionary<string, LiteralType>> arrayElementTypeStack = new();

    /// <summary>
    /// A parallel stack to <see cref="scopeStack"/>, tracking the declared pointee type of each pointer variable
    /// in the current scope chain.
    /// </summary>
    /// <remarks>
    /// Pointer variables are recorded as <see cref="LiteralType.Pointer"/> in <see cref="scopeStack"/>, which
    /// carries no pointee-type information.  This companion stack stores the pointee type separately, following
    /// the exact same pattern as <see cref="arrayElementTypeStack"/>, so that pointer assignment
    /// (<see cref="CheckAssignment"/>), dereference (<see cref="InferDereference"/>) and dereference assignment
    /// (<see cref="CheckDereferenceAssignment"/>) can verify type compatibility.  It is kept in sync with
    /// <see cref="scopeStack"/> by <see cref="PushScope"/> and <see cref="PopScope"/>.
    /// </remarks>
    private readonly Stack<Dictionary<string, LiteralType>> pointerPointeeTypeStack = new();

    /// <summary>
    /// A stack of the declared return types of the functions currently being checked, innermost at the top.
    /// </summary>
    /// <remarks>
    /// <c>null</c> at the top indicates the current function is void (declared without <c>TO FIND</c>).  A new
    /// entry is pushed when <see cref="CheckFunctionDefinition"/> enters a function body and popped when it leaves,
    /// allowing <see cref="CheckReturn"/> to validate <c>AND SO I FIND</c> return values and to reject
    /// <c>MY DUTY IS PREMATURELY DISCHARGED.</c> inside typed functions.
    /// </remarks>
    private readonly Stack<LiteralType?> functionReturnTypeStack = new();

    /// <summary>
    /// A parallel stack to <see cref="functionReturnTypeStack"/>, holding the declared array element type of each
    /// function currently being checked.
    /// </summary>
    /// <remarks>
    /// An entry is <c>null</c> when the function does not return an array.  <see cref="CheckReturn"/> uses it to
    /// compare the element type of a returned array with the declared one.
    /// </remarks>
    private readonly Stack<LiteralType?> functionReturnElementTypeStack = new();

    /// <summary>
    /// The array element type of each array-valued expression that is not a plain variable.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is a <c>SUMMON</c> of a function returning an array or a ternary whose arms are arrays.
    /// </para>
    /// <para>
    /// <see cref="EvaluateExpression(Expression, out bool)"/> yields only a <see cref="LiteralType"/>, which cannot
    /// carry an element type, so <see cref="InferSummon"/> and <see cref="InferTernary"/> record it here, keyed by
    /// node identity, for <see cref="InferArrayElementType"/> to read back.
    /// </para>
    /// </remarks>
    private readonly Dictionary<Expression, LiteralType> expressionElementTypes = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// A parallel stack to <see cref="functionReturnTypeStack"/>, holding the declared pointee type of each
    /// function currently being checked.
    /// </summary>
    /// <remarks>
    /// An entry is <c>null</c> when the function does not return a pointer.  <see cref="CheckReturn"/> uses it to
    /// compare the pointee type of a returned pointer with the declared one.
    /// </remarks>
    private readonly Stack<LiteralType?> functionReturnPointeeTypeStack = new();

    /// <summary>
    /// The pointee type of each pointer-valued expression that is not a plain variable.
    /// </summary>
    /// <remarks>
    /// <para>
    /// an address-of expression,
    /// This can be pointer arithmetic, a <c>SUMMON</c> of a function returning a pointer, or a ternary of pointers.
    /// </para>
    /// <para>
    /// The pointer counterpart of <see cref="expressionElementTypes"/>, read back by <see cref="InferPointeeType"/>.
    /// </para>
    /// </remarks>
    private readonly Dictionary<Expression, LiteralType> expressionPointeeTypes = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Runs both passes over the programme and returns the type-check result.
    /// </summary>
    /// <param name="program">The programme to check.</param>
    /// <param name="sourceFileResolver">An optional delegate that resolves an import filename to its source text, <c>null</c> to leave imported functions unresolved.</param>
    /// <param name="externalFunctions">The catalogue of external functions available to <c>SUMMON</c>, defaulting to <see cref="BindingCatalogue.Default"/>.</param>
    /// <returns>The populated <see cref="TypeCheckResult"/>.</returns>
    internal TypeCheckResult Visit(ProgramNode program, Func<string, string?>? sourceFileResolver = null, BindingCatalogue? externalFunctions = null)
    {
        Dictionary<string, LiteralType> rootScope = new(StringComparer.Ordinal)
        {
            [Keywords.SpecialNames.TheProps] = LiteralType.Array,
        };

        Dictionary<string, LiteralType> rootArrayElementScope = new(StringComparer.Ordinal)
        {
            [Keywords.SpecialNames.TheProps] = LiteralType.String,
        };

        this.scopeStack.Push(rootScope);
        this.arrayElementTypeStack.Push(rootArrayElementScope);
        this.pointerPointeeTypeStack.Push(new(StringComparer.Ordinal));

        this.entryNamespace = this.FindNamespaceDeclaration(program.Statements);
        this.CollectFunctionSignatures(program.Statements, sourceFileResolver, visitedImports: [], namespacePrefix: this.entryNamespace);
        this.SeedExternalFunctionSignatures(externalFunctions ?? BindingCatalogue.Default);
        this.CheckStatements(program.Statements);

        this.scopeStack.Pop();
        this.arrayElementTypeStack.Pop();
        this.pointerPointeeTypeStack.Pop();
        return new(this.model, this.diagnostics.AsReadOnly());
    }

    /// <summary>
    /// Seeds a <see cref="FunctionSignature"/> for each external function into the <see cref="SemanticModel"/>, under
    /// the same qualified-name key <see cref="CollectFunctionSignatures"/> already uses for a Topsy Turvy function.
    /// </summary>
    /// <param name="externalFunctions">The catalogue of external functions to seed.</param>
    /// <remarks>
    /// A Topsy Turvy overload already collected under a key with the same parameter types is left alone: a
    /// Topsy Turvy function shadows an external one of identical signature, so imported functions should never
    /// change the behaviour of an existing programme.  Every other external descriptor is added as its own
    /// overload, since <see cref="BindingCatalogue"/> has already rejected a true duplicate by the time a
    /// descriptor reaches this method.  <see cref="ResolveFunctionOverloads"/> needs no changes at all to see a
    /// seeded signature: it already resolves purely against the model, with no idea whether a given signature came
    /// from a Topsy Turvy function or an external one.
    /// </remarks>
    private void SeedExternalFunctionSignatures(BindingCatalogue externalFunctions)
    {
        foreach (BoundFunctionDescriptor functionDescriptor in externalFunctions.Functions)
        {
            string functionKey = QualifyName(functionDescriptor.Namespace, functionDescriptor.Name);
            FunctionSignature signature = new(
                [.. functionDescriptor.Parameters.Select(static parameter => parameter.Type)],
                functionDescriptor.ReturnType,
                [.. functionDescriptor.Parameters.Select(static parameter => parameter.ArrayElementType)],
                functionDescriptor.ReturnElementType,
                [.. functionDescriptor.Parameters.Select(static _ => (LiteralType?)null)],
                null);

            bool shadowedByTopsyTurvyFunction = this.model.GetFunctionSignatures(functionKey)
                .Any(existing => existing.HasSameParameterTypes(signature));
            if (shadowedByTopsyTurvyFunction)
            {
                continue;
            }

            this.model.AddFunctionSignature(functionKey, signature);
        }
    }

    /// <summary>
    /// Finds the at-most-one namespace declaration in a top-level statement list, emitting an error
    /// diagnostic for a second or subsequent one.
    /// </summary>
    /// <param name="statements">The statements to scan, typically an entire programme or imported file top-level body.</param>
    /// <returns>The dot-joined namespace path, or <c>null</c> if the file declares no namespace.</returns>
    private string? FindNamespaceDeclaration(IReadOnlyList<Statement> statements)
    {
        NamespaceDeclarationNode? declaration = null;
        foreach (Statement statement in statements)
        {
            if (statement is NamespaceDeclarationNode namespaceDeclaration)
            {
                if (declaration is not null)
                {
                    this.Error("A file may declare at most one TOWN.", namespaceDeclaration.Span);
                    continue;
                }

                declaration = namespaceDeclaration;
            }
        }

        return declaration is not null
            ? string.Join('.', declaration.Path)
            : null;
    }

    /// <summary>
    /// Prefixes a function name with its namespace path, if any.
    /// </summary>
    /// <param name="namespacePrefix">The dot-joined namespace path, or <c>null</c> for the global namespace.</param>
    /// <param name="name">The bare function name.</param>
    /// <returns><paramref name="name"/> unchanged when <paramref name="namespacePrefix"/> is <c>null</c>, otherwise <c>"{namespacePrefix}.{name}"</c>.</returns>
    private static string QualifyName(string? namespacePrefix, string name) =>
        namespacePrefix is null
            ? name
            : $"{namespacePrefix}.{name}";

    /// <summary>
    /// Walks the AST to collect all function signatures, including nested functions and those defined in
    /// imported files and stores them in the <see cref="SemanticModel"/>.
    /// </summary>
    /// <param name="statements">The list of statements to process.</param>
    /// <param name="sourceFileResolver">An optional delegate that resolves an import filename to its source text, <c>null</c> to leave imported functions unresolved.</param>
    /// <param name="visitedImports">
    /// The filenames already imported in this pass, so a circular <c>PRAY ADMIT</c> chain terminates rather
    /// than recursing indefinitely.
    /// </param>
    /// <param name="namespacePrefix">
    /// The dot-joined namespace path every function signature collected from <paramref name="statements"/>
    /// is qualified with, or <c>null</c> for the global namespace.  A nested function definition inherits
    /// the same prefix as its enclosing statement list, since a namespace declaration cannot itself be
    /// nested inside a function body.
    /// </param>
    private void CollectFunctionSignatures(IReadOnlyList<Statement> statements, Func<string, string?>? sourceFileResolver, HashSet<string> visitedImports, string? namespacePrefix)
    {
        foreach (Statement statement in statements)
        {
            if (statement is FunctionDefinitionNode function)
            {
                FunctionSignature signature = new(
                    [.. function.Parameters.Select(static parameter => parameter.Type)],
                    function.ReturnType,
                    [.. function.Parameters.Select(static parameter => parameter.ArrayElementType)],
                    function.ReturnArrayElementType,
                    [.. function.Parameters.Select(static parameter => parameter.PointeeType)],
                    function.ReturnPointeeType);

                string key = QualifyName(namespacePrefix, function.Name);
                bool isDuplicate = this.model.GetFunctionSignatures(key)
                    .Any(existing => existing.HasSameParameterTypes(signature));

                if (isDuplicate)
                {
                    this.Error(
                        $"Function '{function.Name}' is already declared with the same parameter types.",
                        function.NameSpan);
                }
                else
                {
                    this.model.AddFunctionSignature(key, signature);
                }

                this.CollectFunctionSignatures(function.Body, sourceFileResolver, visitedImports, namespacePrefix);
            }
            else if (statement is ImportNode importNode && sourceFileResolver is not null && visitedImports.Add(importNode.FilePath))
            {
                this.CollectImportedFunctionSignatures(importNode.FilePath, sourceFileResolver, visitedImports);
            }
        }
    }

    /// <summary>
    /// Resolves and parses a <c>PRAY ADMIT</c> import and collects its function signatures.
    /// </summary>
    /// <remarks>
    /// An unresolvable or unparsable import is silently skipped here, since it will surface as
    /// a proper runtime diagnostic at execution time.  The first pass makes already-valid
    /// imported functions known.  The imported file own namespace, if it declares one via
    /// <c>TOWN</c>, is discovered independently of the importing file namespace and used to
    /// qualify only the functions collected from this call.
    /// </remarks>
    /// <param name="filePath">The imported file's path, as written in the <c>PRAY ADMIT</c> statement.</param>
    /// <param name="sourceFileResolver">Resolves an import's filename to its source text.</param>
    /// <param name="visitedImports">The filenames already imported in this pass.</param>
    private void CollectImportedFunctionSignatures(string filePath, Func<string, string?> sourceFileResolver, HashSet<string> visitedImports)
    {
        string? importedSource = sourceFileResolver(filePath);
        if (importedSource is null)
        {
            return;
        }

        ParseResult parseResult = new TopsyTurvyParser().TryParse(importedSource);
        if (parseResult.Success && parseResult.Program is not null)
        {
            string? importedNamespace = this.FindNamespaceDeclaration(parseResult.Program.Statements);
            this.CollectFunctionSignatures(parseResult.Program.Statements, sourceFileResolver, visitedImports, importedNamespace);
        }
    }

    /// <summary>
    /// Walks the AST to check types of statements and expressions, emitting diagnostics for any type errors or warnings.
    /// </summary>
    /// <param name="statements">The list of statements to process.</param>
    private void CheckStatements(IReadOnlyList<Statement> statements)
    {
        foreach (Statement statement in statements)
        {
            this.CheckStatement(statement);
        }
    }

    /// <summary>
    /// Checks a single statement for type correctness.
    /// </summary>
    /// <param name="statement">The statement to check.</param>
    private void CheckStatement(Statement statement)
    {
        switch (statement)
        {
            case PrincipalBlockNode principalBlock:
                foreach (Statement declaration in principalBlock.Declarations)
                {
                    this.CheckStatement(declaration);
                }

                break;
            case DeclarationNode declaration:
                this.CheckDeclaration(declaration);
                break;
            case ArrayDeclarationNode arrayDeclaration:
                this.CheckArrayDeclaration(arrayDeclaration);
                break;
            case PointerDeclarationNode pointerDeclaration:
                this.CheckPointerDeclaration(pointerDeclaration);
                break;
            case AssignmentNode assignment:
                this.CheckAssignment(assignment);
                break;
            case ArrayElementAssignmentNode arrayAssignment:
                this.CheckArrayElementAssignment(arrayAssignment);
                break;
            case DereferenceAssignmentNode dereferenceAssignment:
                this.CheckDereferenceAssignment(dereferenceAssignment);
                break;
            case InputNode input:
                this.CheckInput(input);
                break;
            case PrintNode print:
                this.EvaluateExpression(print.Expression);
                break;
            case ThrowNode throwNode:
                this.CheckThrow(throwNode);
                break;
            case ReturnNode returnNode:
                this.CheckReturn(returnNode);
                break;
            case ConditionalNode conditional:
                this.CheckConditional(conditional);
                break;
            case SwitchNode switchNode:
                this.CheckSwitch(switchNode);
                break;
            case LoopNode loop:
                this.CheckLoop(loop);
                break;
            case GuardNode guard:
                this.CheckGuard(guard);
                break;
            case AssertNode assertNode:
                this.CheckAssert(assertNode);
                break;
            case TryCatchNode tryCatch:
                this.CheckTryCatch(tryCatch);
                break;
            case FunctionDefinitionNode function:
                this.CheckFunctionDefinition(function);
                break;
            case RecogniseNode recognise:
                this.openNamespaces.Add(string.Join('.', recognise.Path));
                break;
            case ExpressionStatement expressionStatement:
                LiteralType? expressionType = this.EvaluateExpression(expressionStatement.Expression);
                if (expressionType is not null)
                {
                    this.Warn(
                        "Return value discarded: the result of this expression is not assigned.",
                        expressionStatement.Span);
                }

                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Checks a variable declaration for type correctness.
    /// </summary>
    /// <param name="node">The variable declaration node to check.</param>
    private void CheckDeclaration(DeclarationNode node)
    {
        if (node.Type == LiteralType.Null)
        {
            this.Error("AS A NAUGHT is not a valid type annotation.  A concrete type must be specified.", node.Span);
            return;
        }

        this.DeclareSymbol(node.Name, node.Type);
        if (node.InitialValue is not null)
        {
            LiteralType? valueType = this.EvaluateExpression(node.InitialValue, out bool isVoid);
            if (isVoid)
            {
                this.Error(
                    $"Cannot assign void to variable '{node.Name}' declared as {TypeName(node.Type)}.",
                    node.Span);
            }
            else if (valueType is not null && !this.IsAssignableFrom(node.Type, valueType.Value))
            {
                this.Error(
                    $"Cannot assign {TypeName(valueType.Value)} to variable '{node.Name}' declared as {TypeName(node.Type)}.",
                    node.Span);
            }
        }
    }

    /// <summary>
    /// Checks an array declaration for type correctness.
    /// </summary>
    /// <param name="node">The array declaration node to check.</param>
    /// <remarks>
    /// <see cref="ArrayDeclarationNode.SizeExpression"/>, when present, must evaluate to an integer type,
    /// the same rule <see cref="CheckArrayElementAssignment"/> already applies to an array index.  Each
    /// <see cref="ArrayDeclarationNode.InitialValues"/> expression must be assignable to the declared element
    /// type, under the same widening rules as an element assignment.
    /// </remarks>
    private void CheckArrayDeclaration(ArrayDeclarationNode node)
    {
        if (node.ElementType == LiteralType.Null)
        {
            this.Error("A LITTLE LIST OF NAUGHT is not a valid array type.  A concrete element type must be specified.", node.Span);
            return;
        }

        if (node.SizeExpression is not null)
        {
            LiteralType? sizeType = this.EvaluateExpression(node.SizeExpression, out bool sizeIsVoid);
            if (sizeIsVoid)
            {
                this.Error("Array size must be an integer type, got void.", node.Span);
            }
            else if (sizeType is not null && !IntegerTypes.Contains(sizeType.Value))
            {
                this.Error($"Array size must be an integer type, got {TypeName(sizeType.Value)}.", node.Span);
            }
        }

        foreach (Expression initialValue in node.InitialValues)
        {
            LiteralType? initialValueType = this.EvaluateExpression(initialValue, out bool initialValueIsVoid);
            if (initialValueIsVoid)
            {
                this.Error(
                    $"Cannot use void as an element of array '{node.Name}' declared as {TypeName(node.ElementType)}.",
                    initialValue.Span);
            }
            else if (initialValueType is not null && !this.IsAssignableFrom(node.ElementType, initialValueType.Value))
            {
                this.Error(
                    $"Cannot use {TypeName(initialValueType.Value)} as an element of array '{node.Name}' declared as {TypeName(node.ElementType)}.",
                    initialValue.Span);
            }
        }

        this.DeclareSymbol(node.Name, LiteralType.Array);
        this.DeclareArrayElementType(node.Name, node.ElementType);
    }

    /// <summary>
    /// Checks a pointer declaration for type correctness.
    /// </summary>
    /// <remarks>
    /// The <see cref="LiteralType.Null"/> check here rejects <c>NAUGHT</c> as the declared pointee <em>type</em>
    /// (<c>GALLERY PICTURE OF NAUGHT</c>), the same way <see cref="CheckDeclaration"/> and
    /// <see cref="CheckArrayDeclaration"/> reject it as a variable or element type: a pointee slot must name a
    /// concrete type.  This is unrelated to a pointer runtime <em>value</em> being <c>NAUGHT</c>, meaning
    /// unassigned, which remains valid and is permitted separately by <see cref="IsAssignableFrom"/>.
    /// </remarks>
    /// <param name="node">The pointer declaration node to check.</param>
    private void CheckPointerDeclaration(PointerDeclarationNode node)
    {
        if (node.PointeeType == LiteralType.Null)
        {
            this.Error(
                $"A {Keywords.TypeNames.GalleryPictureOf} {Keywords.TypeNames.Naught} is not a valid pointer type.  A concrete pointee type must be specified.",
                node.Span);
            return;
        }

        this.DeclareSymbol(node.Name, LiteralType.Pointer);
        this.DeclarePointerPointeeType(node.Name, node.PointeeType);

        if (node.InitialValue is not null)
        {
            this.CheckPointerAssignmentValue(node.PointeeType, node.InitialValue, node.Span);
        }
    }

    /// <summary>
    /// Checks the value assigned to a pointer variable, whether at declaration or by a later assignment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An address-of expression is checked for an exact pointee-type match against <paramref name="expectedPointeeType"/>
    /// via <see cref="CheckAddressOf"/>, and <c>NAUGHT</c> is always valid.  A literal value is a type error: a
    /// pointer variable is given a pointer only by <c>GALLERY PICTURE TO &lt;variable&gt;</c>, by copying another
    /// pointer of exactly the same pointee type, or by <c>NAUGHT</c>.  This is the same rule that applies to a
    /// pointer passed as a function argument or returned, which are checked by <see cref="InferSummon"/> and
    /// <see cref="CheckReturn"/>.
    /// </para>
    /// <para>
    /// Any other expression, such as another pointer variable, pointer arithmetic (<c>SUM OF</c>/<c>DIFFERENCE OF</c>)
    /// or a <c>SUMMON</c> of a function declared to return a pointer, is accepted as long as it evaluates to
    /// <see cref="LiteralType.Pointer"/> and its pointee type, as recorded by <see cref="InferPointeeType"/>,
    /// exactly equals <paramref name="expectedPointeeType"/>.
    /// </para>
    /// <para>
    /// The value expression is always walked, even when the outer form itself is rejected, so that errors nested
    /// inside it, such as an undeclared identifier, are still reported.
    /// </para>
    /// </remarks>
    /// <param name="expectedPointeeType">The pointer declared pointee type.</param>
    /// <param name="valueExpression">The expression being assigned.</param>
    /// <param name="span">The source span used in error messages.</param>
    private void CheckPointerAssignmentValue(LiteralType expectedPointeeType, Expression valueExpression, SourceSpan span)
    {
        if (valueExpression is LiteralNode { Type: LiteralType.Null })
        {
            return;
        }

        if (valueExpression is AddressOfExpressionNode addressOf)
        {
            this.CheckAddressOf(addressOf, expectedPointeeType);
            return;
        }

        if (valueExpression is LiteralNode)
        {
            this.EvaluateExpression(valueExpression);
            this.Error(
                $"A pointer may only be assigned {Keywords.Pointers.GalleryPictureTo} <variable>, {Keywords.Literals.Naught}, or another pointer of the same pointee type.",
                span);
            return;
        }

        LiteralType? valueType = this.EvaluateExpression(valueExpression, out bool isVoid);
        if (isVoid)
        {
            this.Error("Cannot assign void to a pointer variable.", span);
        }
        else if (valueType is not null && valueType.Value != LiteralType.Pointer)
        {
            this.Error($"Cannot assign {TypeName(valueType.Value)} to a pointer variable.", span);
        }
        else if (valueType == LiteralType.Pointer && this.InferPointeeType(valueExpression) is LiteralType valuePointeeType && valuePointeeType != expectedPointeeType)
        {
            this.Error(
                $"Cannot assign {PointerTypeName(valuePointeeType)} to a pointer variable declared as {PointerTypeName(expectedPointeeType)}.",
                span);
        }
    }

    /// <summary>
    /// Checks that an address-of expression resolved pointee type exactly matches an expected pointee type.
    /// </summary>
    /// <remarks>
    /// Matching is exact: unlike ordinary assignment, no numeric widening is permitted, since a pointer aliases
    /// real storage and a write through it must preserve that storage actual type.  When the target variable is
    /// an array, its declared element type stands in for the pointee type; when it is a YARN, <c>STITCH</c>
    /// stands in, since both decay to a pointer at their first element or character.
    /// </remarks>
    /// <param name="node">The address-of expression to check.</param>
    /// <param name="expectedPointeeType">The pointee type the resulting pointer must exactly match.</param>
    private void CheckAddressOf(AddressOfExpressionNode node, LiteralType expectedPointeeType)
    {
        LiteralType? targetType = this.LookupSymbol(node.VariableName);
        if (targetType is null)
        {
            this.Error($"'{node.VariableName}' is not declared.", node.Span);
            return;
        }

        LiteralType actualPointeeType;
        if (targetType.Value == LiteralType.Array)
        {
            LiteralType? elementType = this.LookupArrayElementType(node.VariableName);
            if (elementType is null)
            {
                return;
            }

            actualPointeeType = elementType.Value;
        }
        else if (targetType.Value == LiteralType.String)
        {
            actualPointeeType = LiteralType.Char;
        }
        else
        {
            actualPointeeType = targetType.Value;
        }

        if (actualPointeeType != expectedPointeeType)
        {
            this.Error(
                $"Cannot point a {Keywords.TypeNames.GalleryPictureOf} {TypeName(expectedPointeeType)} at '{node.VariableName}' ({TypeName(actualPointeeType)}).",
                node.Span);
        }
    }

    /// <summary>
    /// Checks an assignment statement for type correctness.
    /// </summary>
    /// <param name="node">The assignment node to check.</param>
    private void CheckAssignment(AssignmentNode node)
    {
        LiteralType? declaredType = this.LookupSymbol(node.Target);

        if (declaredType == LiteralType.Pointer)
        {
            LiteralType? pointeeType = this.LookupPointerPointeeType(node.Target);
            if (pointeeType is not null)
            {
                this.CheckPointerAssignmentValue(pointeeType.Value, node.Value, node.Span);
            }
            else
            {
                this.EvaluateExpression(node.Value);
            }

            return;
        }

        LiteralType? valueType = this.EvaluateExpression(node.Value, out bool isVoid);

        if (declaredType is null)
        {
            this.Error($"'{node.Target}' is not declared.", node.Span);
            return;
        }

        if (isVoid)
        {
            this.Error($"Cannot assign void to '{node.Target}' (declared as {TypeName(declaredType.Value)}).", node.Span);
            return;
        }

        if (valueType is null)
        {
            return;
        }

        if (!this.IsAssignableFrom(declaredType.Value, valueType.Value))
        {
            this.Error(
                $"Cannot assign {TypeName(valueType.Value)} to '{node.Target}' (declared as {TypeName(declaredType.Value)}).",
                node.Span);
        }
        else if (declaredType.Value == LiteralType.Array && valueType.Value == LiteralType.Array)
        {
            LiteralType? declaredElementType = this.LookupArrayElementType(node.Target);
            LiteralType? valueElementType = this.InferArrayElementType(node.Value);
            if (declaredElementType is not null && valueElementType is not null && declaredElementType != valueElementType)
            {
                this.Error(
                    $"Cannot assign {ArrayTypeName(valueElementType.Value)} to '{node.Target}' (declared as {ArrayTypeName(declaredElementType.Value)}).",
                    node.Span);
            }
        }
    }

    /// <summary>
    /// Checks an array element assignment statement for type correctness.
    /// </summary>
    /// <param name="node">The array element assignment node to check.</param>
    private void CheckArrayElementAssignment(ArrayElementAssignmentNode node)
    {
        LiteralType? indexType = this.EvaluateExpression(node.Index, out bool indexIsVoid);
        LiteralType? valueType = this.EvaluateExpression(node.Value, out bool valueIsVoid);

        if (indexIsVoid)
        {
            this.Error("Array index must be an integer type, got void.", node.Span);
        }
        else if (indexType is not null && !IntegerTypes.Contains(indexType.Value))
        {
            this.Error($"Array index must be an integer type, got {TypeName(indexType.Value)}.", node.Span);
        }

        LiteralType? elementType = this.LookupArrayElementType(node.ArrayName);
        if (elementType is not null && valueIsVoid)
        {
            this.Error(
                $"Cannot assign void to element of array '{node.ArrayName}' declared as {TypeName(elementType.Value)}.",
                node.Span);
        }
        else if (elementType is not null && valueType is not null && !this.IsAssignableFrom(elementType.Value, valueType.Value))
        {
            this.Error(
                $"Cannot assign {TypeName(valueType.Value)} to element of array '{node.ArrayName}' declared as {TypeName(elementType.Value)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks a pointer write-through assignment statement for type correctness.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="CheckPointerAssignmentValue"/>, which governs re-pointing a pointer variable itself,
    /// this governs an ordinary write to the location the pointer already refers to, so it uses the same
    /// widening rules as any other assignment via <see cref="IsAssignableFrom"/>.
    /// </remarks>
    /// <param name="node">The dereference assignment node to check.</param>
    private void CheckDereferenceAssignment(DereferenceAssignmentNode node)
    {
        LiteralType? declaredType = this.LookupSymbol(node.PointerName);
        LiteralType? valueType = this.EvaluateExpression(node.Value, out bool isVoid);

        if (declaredType is null)
        {
            this.Error($"'{node.PointerName}' is not declared.", node.Span);
            return;
        }

        if (declaredType.Value != LiteralType.Pointer)
        {
            this.Error($"'{node.PointerName}' is not a pointer.", node.Span);
            return;
        }

        LiteralType? pointeeType = this.LookupPointerPointeeType(node.PointerName);
        if (pointeeType is not null && isVoid)
        {
            this.Error(
                $"Cannot assign void through pointer '{node.PointerName}' declared as {Keywords.TypeNames.GalleryPictureOf} {TypeName(pointeeType.Value)}.",
                node.Span);
        }
        else if (pointeeType is not null && valueType is not null && !this.IsAssignableFrom(pointeeType.Value, valueType.Value))
        {
            this.Error(
                $"Cannot assign {TypeName(valueType.Value)} through pointer '{node.PointerName}' declared as {Keywords.TypeNames.GalleryPictureOf} {TypeName(pointeeType.Value)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks an input statement for type correctness.
    /// </summary>
    /// <param name="node">The input node to check.</param>
    private void CheckInput(InputNode node)
    {
        LiteralType? declaredType = this.LookupSymbol(node.Target);
        if (declaredType is null)
        {
            this.Error($"'{node.Target}' is not declared.", node.Span);
            return;
        }

        if (declaredType.Value != LiteralType.String)
        {
            this.Error(
                $"PRAY TELL can only target a YARN variable: '{node.Target}' is declared as {TypeName(declaredType.Value)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks a throw statement for type correctness.
    /// </summary>
    /// <param name="node">The throw node to check.</param>
    private void CheckThrow(ThrowNode node)
    {
        LiteralType? valueType = this.EvaluateExpression(node.Value, out bool isVoid);
        if (isVoid)
        {
            this.Error("A HIDEOUS CURSE ON requires a YARN value, got void.", node.Span);
        }
        else if (valueType is not null && valueType.Value != LiteralType.String)
        {
            this.Error(
                $"A HIDEOUS CURSE ON requires a YARN value, got {TypeName(valueType.Value)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks a return statement for type correctness.
    /// </summary>
    /// <param name="node">The return node to check.</param>
    private void CheckReturn(ReturnNode node)
    {
        LiteralType? currentReturnType = this.functionReturnTypeStack.Count > 0
            ? this.functionReturnTypeStack.Peek()
            : null;

        if (node.Value is null)
        {
            if (currentReturnType is not null)
            {
                this.Error(
                    $"MY DUTY IS PREMATURELY DISCHARGED cannot appear in a function declared TO FIND {TypeName(currentReturnType.Value)}.",
                    node.Span);
            }

            return;
        }

        LiteralType? valueType = this.EvaluateExpression(node.Value, out bool isVoid);
        if (this.functionReturnTypeStack.Count == 0)
        {
            this.Error("AND SO I FIND cannot appear outside a function.", node.Span);
            return;
        }

        if (currentReturnType is null)
        {
            this.Error("AND SO I FIND cannot appear in a void function (no TO FIND declared).", node.Span);
            return;
        }

        if (isVoid)
        {
            this.Error(
                $"Cannot return void from a function declared TO FIND {TypeName(currentReturnType.Value)}.",
                node.Span);
        }
        else if (valueType is not null && !this.IsAssignableFrom(currentReturnType.Value, valueType.Value))
        {
            this.Error(
                $"Cannot return {TypeName(valueType.Value)} from a function declared TO FIND {TypeName(currentReturnType.Value)}.",
                node.Span);
        }
        else if (currentReturnType.Value == LiteralType.Pointer && valueType == LiteralType.Pointer)
        {
            LiteralType? declaredPointeeType = this.functionReturnPointeeTypeStack.Peek();
            LiteralType? valuePointeeType = this.InferPointeeType(node.Value);
            if (declaredPointeeType is not null && valuePointeeType is not null && declaredPointeeType != valuePointeeType)
            {
                this.Error(
                    $"Cannot return {PointerTypeName(valuePointeeType.Value)} from a function declared TO FIND {PointerTypeName(declaredPointeeType.Value)}.",
                    node.Span);
            }
        }
        else if (currentReturnType.Value == LiteralType.Array && valueType == LiteralType.Array)
        {
            LiteralType? declaredElementType = this.functionReturnElementTypeStack.Peek();
            LiteralType? valueElementType = this.InferArrayElementType(node.Value);
            if (declaredElementType is not null && valueElementType is not null && declaredElementType != valueElementType)
            {
                this.Error(
                    $"Cannot return {ArrayTypeName(valueElementType.Value)} from a function declared TO FIND {ArrayTypeName(declaredElementType.Value)}.",
                    node.Span);
            }
        }
    }

    /// <summary>
    /// Checks a conditional statement for type correctness.
    /// </summary>
    /// <param name="node">The conditional node to check.</param>
    private void CheckConditional(ConditionalNode node)
    {
        LiteralType? conditionType = this.EvaluateExpression(node.Condition, out bool conditionIsVoid);
        if (conditionIsVoid)
        {
            this.Error("SHOULD IT TRANSPIRE THAT condition must be DECREE, got void.", node.Condition.Span);
        }
        else if (conditionType is not null && conditionType.Value != LiteralType.Boolean)
        {
            this.Error(
                $"SHOULD IT TRANSPIRE THAT condition must be DECREE, got {TypeName(conditionType.Value)}.",
                node.Condition.Span);
        }

        this.PushScope();
        this.CheckStatements(node.TrueBlock);
        this.PopScope();

        foreach (ElseIfBranch elseIf in node.ElseIfs)
        {
            LiteralType? elseIfConditionType = this.EvaluateExpression(elseIf.Condition, out bool elseIfConditionIsVoid);
            if (elseIfConditionIsVoid)
            {
                this.Error("OR, IF NOT, condition must be DECREE, got void.", elseIf.Condition.Span);
            }
            else if (elseIfConditionType is not null && elseIfConditionType.Value != LiteralType.Boolean)
            {
                this.Error(
                    $"OR, IF NOT, condition must be DECREE, got {TypeName(elseIfConditionType.Value)}.",
                    elseIf.Condition.Span);
            }

            this.PushScope();
            this.CheckStatements(elseIf.Block);
            this.PopScope();
        }

        if (node.ElseBlock.Count > 0)
        {
            this.PushScope();
            this.CheckStatements(node.ElseBlock);
            this.PopScope();
        }
    }

    /// <summary>
    /// Checks a switch statement for type correctness.
    /// </summary>
    /// <param name="node">The switch node to check.</param>
    private void CheckSwitch(SwitchNode node)
    {
        LiteralType? switchType = this.EvaluateExpression(node.Expression, out bool switchIsVoid);
        if (switchIsVoid)
        {
            this.Error("IN WHICH CAPACITY? expression cannot be void.", node.Span);
        }

        foreach (SwitchCase switchCase in node.Cases)
        {
            if (switchType is not null && switchCase.Literal is not null)
            {
                LiteralType? caseType = InferLiteralValueType(switchCase.Literal);
                if (caseType is not null && !this.IsAssignableFrom(switchType.Value, caseType.Value))
                {
                    this.Error(
                        $"WHEN ACTING AS case type {TypeName(caseType.Value)} does not match IN WHICH CAPACITY? expression type {TypeName(switchType.Value)}.",
                        node.Span);
                }
            }

            this.PushScope();
            this.CheckStatements(switchCase.Block);
            this.PopScope();
        }

        if (node.DefaultBlock.Count > 0)
        {
            this.PushScope();
            this.CheckStatements(node.DefaultBlock);
            this.PopScope();
        }
    }

    /// <summary>
    /// Checks a loop statement for type correctness.
    /// </summary>
    /// <param name="node">The loop node to check.</param>
    private void CheckLoop(LoopNode node)
    {
        if (node.Condition is not null)
        {
            LiteralType? conditionType = this.EvaluateExpression(node.Condition, out bool conditionIsVoid);
            if (conditionIsVoid)
            {
                this.Error("Loop condition must be DECREE, got void.", node.Condition.Span);
            }
            else if (conditionType is not null && conditionType.Value != LiteralType.Boolean)
            {
                this.Error(
                    $"Loop condition must be DECREE, got {TypeName(conditionType.Value)}.",
                    node.Condition.Span);
            }
        }

        this.PushScope();
        if (node.LoopVariable is not null)
        {
            this.DeclareSymbol(node.LoopVariable, LiteralType.Integer);
        }

        this.CheckStatements(node.Body);
        this.PopScope();
    }

    /// <summary>
    /// Checks a guard statement for type correctness.
    /// </summary>
    /// <param name="node">The guard node to check.</param>
    private void CheckGuard(GuardNode node)
    {
        LiteralType? conditionType = this.EvaluateExpression(node.Condition, out bool conditionIsVoid);
        if (conditionIsVoid)
        {
            this.Error("YEOMAN condition must be DECREE, got void.", node.Condition.Span);
        }
        else if (conditionType is not null && conditionType.Value != LiteralType.Boolean)
        {
            this.Error(
                $"YEOMAN condition must be DECREE, got {TypeName(conditionType.Value)}.",
                node.Condition.Span);
        }
    }

    /// <summary>
    /// Checks an assert statement for type correctness.
    /// </summary>
    /// <param name="node">The assert node to check.</param>
    private void CheckAssert(AssertNode node)
    {
        LiteralType? conditionType = this.EvaluateExpression(node.Condition, out bool conditionIsVoid);
        if (conditionIsVoid)
        {
            this.Error("THE LAW IS condition must be DECREE, got void.", node.Condition.Span);
        }
        else if (conditionType is not null && conditionType.Value != LiteralType.Boolean)
        {
            this.Error(
                $"THE LAW IS condition must be DECREE, got {TypeName(conditionType.Value)}.",
                node.Condition.Span);
        }

        LiteralType? messageType = this.EvaluateExpression(node.ErrorMessage, out bool messageIsVoid);
        if (messageIsVoid)
        {
            this.Error("THE LAW IS error message must be YARN, got void.", node.ErrorMessage.Span);
        }
        else if (messageType is not null && messageType.Value != LiteralType.String)
        {
            this.Error(
                $"THE LAW IS error message must be YARN, got {TypeName(messageType.Value)}.",
                node.ErrorMessage.Span);
        }
    }

    /// <summary>
    /// Checks a try-catch statement for type correctness.
    /// </summary>
    /// <param name="node">The try-catch node to check.</param>
    private void CheckTryCatch(TryCatchNode node)
    {
        this.EvaluateExpression(node.Operation);

        this.PushScope();
        this.CheckStatements(node.SuccessBlock);
        this.PopScope();

        this.PushScope();
        this.DeclareSymbol(node.CaughtValueName, LiteralType.String);
        this.CheckStatements(node.ExceptionBlock);
        this.PopScope();
    }

    /// <summary>
    /// Checks a function definition for type correctness.
    /// </summary>
    /// <param name="node">The function definition node to check.</param>
    /// <remarks>
    /// An array-typed parameter has its element type declared via <see cref="DeclareArrayElementType"/>, the same
    /// helper an ordinary array variable declaration uses, so the parameter can be indexed, have its length read,
    /// or itself be passed to another array parameter inside the body exactly like an array variable.  An
    /// array-typed return declared with a <c>NAUGHT</c> element type is rejected here, mirroring
    /// the equivalent rejection in <see cref="CheckArrayDeclaration"/> for a variable declaration.
    /// A pointer-typed parameter is handled the same way: its pointee type is declared via
    /// <see cref="DeclarePointerPointeeType"/>, so <c>VIEW FROM</c>, write-through and re-pointing work on it inside the
    /// body like on a pointer variable, and a <c>NAUGHT</c> pointee type is rejected for a parameter and for a return
    /// type.  The declared array element type and pointee type of the return are pushed onto
    /// <see cref="functionReturnElementTypeStack"/> and <see cref="functionReturnPointeeTypeStack"/> respectively for
    /// <see cref="CheckReturn"/> to compare against.
    /// </remarks>
    private void CheckFunctionDefinition(FunctionDefinitionNode node)
    {
        this.PushScope();
        this.functionReturnTypeStack.Push(node.ReturnType);
        this.functionReturnElementTypeStack.Push(node.ReturnArrayElementType);
        this.functionReturnPointeeTypeStack.Push(node.ReturnPointeeType);

        if (node.ReturnType == LiteralType.Pointer && node.ReturnPointeeType is null or LiteralType.Null)
        {
            this.Error(
                $"A {Keywords.TypeNames.GalleryPictureOf} {Keywords.TypeNames.Naught} is not a valid return type for '{node.Name}'.  A concrete pointee type must be specified.",
                node.Span);
        }

        if (node.ReturnType == LiteralType.Array && node.ReturnArrayElementType is null or LiteralType.Null)
        {
            this.Error(
                $"A LITTLE LIST OF NAUGHT is not a valid return type for '{node.Name}'.  A concrete element type must be specified.",
                node.Span);
        }

        foreach (TypedParameter parameter in node.Parameters)
        {
            this.DeclareSymbol(parameter.Name, parameter.Type);

            if (parameter.Type == LiteralType.Pointer)
            {
                if (parameter.PointeeType is null or LiteralType.Null)
                {
                    this.Error(
                        $"A {Keywords.TypeNames.GalleryPictureOf} {Keywords.TypeNames.Naught} is not a valid pointer type for parameter '{parameter.Name}'.  A concrete pointee type must be specified.",
                        parameter.Span);
                }
                else
                {
                    this.DeclarePointerPointeeType(parameter.Name, parameter.PointeeType.Value);
                }

                continue;
            }

            if (parameter.Type != LiteralType.Array)
            {
                continue;
            }

            if (parameter.ArrayElementType is null or LiteralType.Null)
            {
                this.Error(
                    $"A LITTLE LIST OF NAUGHT is not a valid array type for parameter '{parameter.Name}'.  A concrete element type must be specified.",
                    parameter.Span);
            }
            else
            {
                this.DeclareArrayElementType(parameter.Name, parameter.ArrayElementType.Value);
            }
        }

        this.CheckStatements(node.Body);
        this.functionReturnPointeeTypeStack.Pop();
        this.functionReturnElementTypeStack.Pop();
        this.functionReturnTypeStack.Pop();
        this.PopScope();
    }

    /// <summary>
    /// Evaluates an expression and returns its inferred <see cref="LiteralType"/>, or <c>null</c> if the type cannot be determined.
    /// </summary>
    /// <param name="expression">The expression to evaluate.</param>
    /// <returns>The inferred type of the expression, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? EvaluateExpression(Expression expression) => this.EvaluateExpression(expression, out _);

    /// <summary>
    /// Evaluates an expression and returns its inferred <see cref="LiteralType"/>, additionally reporting whether
    /// the expression is a call to a void function.
    /// </summary>
    /// <param name="expression">The expression to evaluate.</param>
    /// <param name="isVoid">Set to <c>true</c> when the expression is a <c>SUMMON</c> call to a void function.</param>
    /// <returns>The inferred type of the expression, or <c>null</c> if the type cannot be determined or the expression is void.</returns>
    /// <remarks>
    /// A void function call is the only expression shape that can itself be void: every other kind either
    /// resolves to a concrete type or fails to infer for an unrelated reason, such as an undeclared identifier or an
    /// already-reported operand error. <paramref name="isVoid"/> lets a caller distinguish "could not infer a
    /// type" from "this is genuinely void," which a bare <c>null</c> result cannot do on its own.
    /// </remarks>
    private LiteralType? EvaluateExpression(Expression expression, out bool isVoid)
    {
        isVoid = false;
        LiteralType? result;
        if (expression is PrefixExpressionNode prefix)
        {
            result = this.InferPrefixExpression(prefix, out isVoid);
        }
        else
        {
            result = expression switch
            {
                LiteralNode literal => InferLiteralNode(literal),
                IdentifierNode identifier => this.InferIdentifier(identifier),
                TernaryExpressionNode ternary => this.InferTernary(ternary),
                ExpressionCastNode cast => cast.NewType,
                ArrayIndexNode arrayIndex => this.InferArrayIndex(arrayIndex),
                ArrayLengthNode arrayLength => this.InferArrayLength(arrayLength),
                AddressOfExpressionNode addressOf => this.InferAddressOf(addressOf),
                DereferenceExpressionNode dereference => this.InferDereference(dereference),
                _ => null
            };
        }

        if (result is not null)
        {
            this.model.SetExpressionType(expression, result);
        }

        return result;
    }

    /// <summary>
    /// Infers the type of a literal node.
    /// </summary>
    /// <param name="node">The literal node to infer the type of.</param>
    /// <returns>The inferred type of the literal node.</returns>
    private static LiteralType? InferLiteralNode(LiteralNode node) => node.Type;

    /// <summary>
    /// Infers the type of an identifier node.
    /// </summary>
    /// <param name="node">The identifier node to infer the type of.</param>
    /// <returns>The inferred type of the identifier node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferIdentifier(IdentifierNode node)
    {
        LiteralType? type = this.LookupSymbol(node.Name);
        if (type is null)
        {
            this.Error($"'{node.Name}' is not declared.", node.Span);
        }

        return type;
    }

    /// <summary>
    /// Infers the type of a prefix expression node based on its operator and argument types.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <param name="isVoid">Set to <c>true</c> when the node is a <c>SUMMON</c> call to a void function.</param>
    /// <returns>The inferred type of the prefix expression node, or <c>null</c> if the type cannot be determined.</returns>
    /// <remarks>
    /// <see cref="Operator.Summon"/> is the only operator whose own result can be void; every other operator
    /// always produces a concrete type (or fails independently), so <paramref name="isVoid"/> is only ever set by
    /// <see cref="InferSummon"/>.
    /// </remarks>
    private LiteralType? InferPrefixExpression(PrefixExpressionNode node, out bool isVoid)
    {
        if (node.Operator == Operator.Summon)
        {
            return this.InferSummon(node, out isVoid);
        }

        isVoid = false;
        return node.Operator switch
        {
            Operator.Both => this.InferBooleanOperator(node),
            Operator.Either => this.InferBooleanOperator(node),
            Operator.HardlyEver => this.InferBooleanOperator(node),
            Operator.AllOf => this.InferBooleanOperator(node),
            Operator.AnyOf => this.InferBooleanOperator(node),
            Operator.Sum => this.InferArithmeticOperator(node),
            Operator.Difference => this.InferArithmeticOperator(node),
            Operator.Product => this.InferArithmeticOperator(node),
            Operator.Quotient => this.InferArithmeticOperator(node),
            Operator.Remainder => this.InferArithmeticOperator(node),
            Operator.Larger => this.InferArithmeticOperator(node),
            Operator.Smaller => this.InferArithmeticOperator(node),
            Operator.Alike => this.InferEqualityOperator(node),
            Operator.Unlike => this.InferEqualityOperator(node),
            Operator.PreAdamite => this.InferComparisonOperator(node),
            Operator.LowerDegree => this.InferComparisonOperator(node),
            Operator.ChordOf => this.InferBitwiseOperator(node),
            Operator.HarmonyOf => this.InferBitwiseOperator(node),
            Operator.DiscordOf => this.InferBitwiseOperator(node),
            Operator.InversionOf => this.InferBitwiseOperator(node),
            Operator.TranspositionUp => this.InferTranspositionOperator(node),
            Operator.TranspositionDown => this.InferTranspositionOperator(node),
            Operator.WovenOf => LiteralType.String,
            _ => null
        };
    }

    /// <summary>
    /// Infers the type of a boolean operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The inferred type of the boolean operator prefix expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferBooleanOperator(PrefixExpressionNode node)
    {
        foreach (Expression argument in node.Arguments)
        {
            LiteralType? argumentType = this.EvaluateExpression(argument, out bool isVoid);
            if (isVoid)
            {
                this.Error($"{node.Operator} operand must be DECREE, got void.", argument.Span);
            }
            else if (argumentType is not null && argumentType.Value != LiteralType.Boolean)
            {
                this.Error(
                    $"{node.Operator} operand must be DECREE, got {TypeName(argumentType.Value)}.",
                    argument.Span);
            }
        }

        return LiteralType.Boolean;
    }

    /// <summary>
    /// Infers the type of an arithmetic operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The inferred type of the arithmetic operator prefix expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferArithmeticOperator(PrefixExpressionNode node)
    {
        bool isAdditive = node.Operator is Operator.Sum or Operator.Difference;

        LiteralType? widenedType = null;
        for (int i = 0; i < node.Arguments.Count; i++)
        {
            Expression argument = node.Arguments[i];
            LiteralType? argumentType = this.EvaluateExpression(argument, out bool isVoid);
            if (isVoid)
            {
                this.Error($"{node.Operator} operand must be numeric, got void.", argument.Span);
                return null;
            }

            if (argumentType is null)
            {
                continue;
            }

            if (isAdditive && i == 0 && argumentType.Value == LiteralType.Pointer)
            {
                return this.InferPointerArithmetic(node);
            }

            if (!NumericTypes.Contains(argumentType.Value))
            {
                this.Error(
                    $"{node.Operator} operand must be numeric, got {TypeName(argumentType.Value)}.",
                    argument.Span);

                return null;
            }

            widenedType = widenedType is null
                ? argumentType
                : Widen(widenedType.Value, argumentType.Value);
        }

        return widenedType;
    }

    /// <summary>
    /// Infers the type of pointer arithmetic: a <c>SUM OF</c> or <c>DIFFERENCE OF</c> expression whose first
    /// operand is a pointer.
    /// </summary>
    /// <remarks>
    /// The first operand has already been evaluated as <see cref="LiteralType.Pointer"/> by the caller.  Whether
    /// the pointer actually supports arithmetic, meaning it targets an array or YARN element rather than a single
    /// variable, is a property of its runtime target rather than of its declared type, so it cannot be checked
    /// here; it is enforced instead at the point of the arithmetic operation by the runtime pointer target.  The
    /// result points at the same type as the first operand, so that pointee type is recorded in
    /// <see cref="expressionPointeeTypes"/> for the surrounding check to compare.
    /// </remarks>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns><see cref="LiteralType.Pointer"/>.</returns>
    private LiteralType? InferPointerArithmetic(PrefixExpressionNode node)
    {
        if (node.Arguments.Count < 2)
        {
            this.Error($"{node.Operator} on a pointer requires an offset operand.", node.Span);
            return LiteralType.Pointer;
        }

        LiteralType? offsetType = this.EvaluateExpression(node.Arguments[1], out bool offsetIsVoid);
        if (offsetIsVoid)
        {
            this.Error($"{node.Operator} on a pointer requires an integer offset, got void.", node.Arguments[1].Span);
        }
        else if (offsetType is not null && !IntegerTypes.Contains(offsetType.Value))
        {
            this.Error(
                $"{node.Operator} on a pointer requires an integer offset, got {TypeName(offsetType.Value)}.",
                node.Arguments[1].Span);
        }

        if (this.InferPointeeType(node.Arguments[0]) is LiteralType operandPointeeType)
        {
            this.expressionPointeeTypes[node] = operandPointeeType;
        }

        return LiteralType.Pointer;
    }

    /// <summary>
    /// Infers the type of an equality operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The inferred type of the equality operator prefix expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferEqualityOperator(PrefixExpressionNode node)
    {
        if (node.Arguments.Count < 2)
        {
            return LiteralType.Boolean;
        }

        LiteralType? leftType = this.EvaluateExpression(node.Arguments[0], out bool leftIsVoid);
        LiteralType? rightType = this.EvaluateExpression(node.Arguments[1], out bool rightIsVoid);
        if (leftIsVoid || rightIsVoid)
        {
            this.Error($"{node.Operator} cannot compare a void value.", node.Span);
        }
        else if (leftType is not null && rightType is not null)
        {
            if (!this.AreCompatible(leftType.Value, rightType.Value))
            {
                this.Error(
                    $"{node.Operator} cannot compare {TypeName(leftType.Value)} and {TypeName(rightType.Value)}.",
                    node.Span);
            }
        }

        return LiteralType.Boolean;
    }

    /// <summary>
    /// Infers the type of a comparison operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The inferred type of the comparison operator prefix expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferComparisonOperator(PrefixExpressionNode node)
    {
        foreach (Expression argument in node.Arguments)
        {
            LiteralType? argumentType = this.EvaluateExpression(argument, out bool isVoid);
            if (isVoid)
            {
                this.Error($"{node.Operator} operand must be numeric, got void.", argument.Span);
            }
            else if (argumentType is not null && !NumericTypes.Contains(argumentType.Value))
            {
                this.Error(
                    $"{node.Operator} operand must be numeric, got {TypeName(argumentType.Value)}.",
                    argument.Span);
            }
        }

        return LiteralType.Boolean;
    }

    /// <summary>
    /// Infers the type of a bitwise operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The inferred type of the bitwise operator prefix expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferBitwiseOperator(PrefixExpressionNode node)
    {
        LiteralType? widenedType = null;
        foreach (Expression argument in node.Arguments)
        {
            LiteralType? argumentType = this.EvaluateExpression(argument, out bool isVoid);
            if (isVoid)
            {
                this.Error($"{node.Operator} requires integer operands, got void.", argument.Span);
                return null;
            }

            if (argumentType is null)
            {
                continue;
            }

            if (!IntegerTypes.Contains(argumentType.Value))
            {
                this.Error(
                    $"{node.Operator} requires integer operands, got {TypeName(argumentType.Value)}.",
                    argument.Span);
                return null;
            }

            widenedType = widenedType is null
                ? argumentType
                : Widen(widenedType.Value, argumentType.Value);
        }

        return widenedType;
    }

    /// <summary>
    /// Infers the type of a <see cref="Operator.TranspositionUp"/> or <see cref="Operator.TranspositionDown"/>
    /// prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The inferred type of the shifted value (<c>Arguments[0]</c>), or <c>null</c> if it cannot be determined.</returns>
    private LiteralType? InferTranspositionOperator(PrefixExpressionNode node)
    {
        LiteralType? valueType = this.EvaluateExpression(node.Arguments[0], out bool valueIsVoid);
        if (valueIsVoid)
        {
            this.Error($"{node.Operator} requires integer operands, got void.", node.Arguments[0].Span);
            return null;
        }

        if (valueType is not null && !IntegerTypes.Contains(valueType.Value))
        {
            this.Error(
                $"{node.Operator} requires integer operands, got {TypeName(valueType.Value)}.",
                node.Arguments[0].Span);

            return null;
        }

        if (node.Arguments.Count > 1)
        {
            LiteralType? shiftType = this.EvaluateExpression(node.Arguments[1], out bool shiftIsVoid);
            if (shiftIsVoid)
            {
                this.Error($"{node.Operator} BY clause requires an integer operand, got void.", node.Arguments[1].Span);
            }
            else if (shiftType is not null && !IntegerTypes.Contains(shiftType.Value))
            {
                this.Error(
                    $"{node.Operator} BY clause requires an integer operand, got {TypeName(shiftType.Value)}.",
                    node.Arguments[1].Span);
            }
        }

        return valueType;
    }

    /// <summary>
    /// Infers the type of a summon operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <param name="isVoid">Set to <c>true</c> when the resolved function is void.</param>
    /// <returns>The inferred type of the summon operator prefix expression node, or <c>null</c> if the type cannot be determined or the function is void.</returns>
    private LiteralType? InferSummon(PrefixExpressionNode node, out bool isVoid)
    {
        isVoid = false;
        if (node.Arguments.Count == 0 || node.Arguments[0] is not IdentifierNode functionIdentifier)
        {
            return null;
        }

        IReadOnlyList<FunctionSignature>? overloads = this.ResolveFunctionOverloads(functionIdentifier.Name, node.Span);
        if (overloads is null)
        {
            return null;
        }

        IReadOnlyList<Expression> callArguments = [.. node.Arguments.Skip(1)];
        List<FunctionSignature> arityMatches = [.. overloads.Where(signature => signature.ParameterTypes.Count == callArguments.Count)];
        if (arityMatches.Count == 0)
        {
            string arities = string.Join(" or ", overloads.Select(static signature => signature.ParameterTypes.Count).Distinct().OrderBy(static count => count));
            this.Error(
                $"Function '{functionIdentifier.Name}' expects {arities} argument(s), got {callArguments.Count}.",
                node.Span);

            return null;
        }

        LiteralType?[] argumentTypes = new LiteralType?[callArguments.Count];
        LiteralType?[] argumentElementTypes = new LiteralType?[callArguments.Count];
        LiteralType?[] argumentPointeeTypes = new LiteralType?[callArguments.Count];
        bool anyArgumentVoid = false;
        for (int i = 0; i < callArguments.Count; i++)
        {
            argumentTypes[i] = this.EvaluateExpression(callArguments[i], out bool argumentIsVoid);
            if (argumentIsVoid)
            {
                this.Error($"Argument {i + 1} of '{functionIdentifier.Name}' cannot be void.", callArguments[i].Span);
                anyArgumentVoid = true;
            }
            else if (argumentTypes[i] == LiteralType.Array)
            {
                argumentElementTypes[i] = this.InferArrayElementType(callArguments[i]);
            }
            else if (argumentTypes[i] == LiteralType.Pointer)
            {
                argumentPointeeTypes[i] = this.InferPointeeType(callArguments[i]);
            }
        }

        if (anyArgumentVoid)
        {
            return null;
        }

        // Pick the arity-matching candidate with the lowest ScoreOverload distance (0 = exact match on every
        // parameter, higher = more widening needed). A tie for lowest score between two or more candidates
        // means the call does not favour one overload over the other, so it is reported as ambiguous rather
        // than silently picking whichever candidate happened to be scored first.
        FunctionSignature? bestMatchSignature = null;
        int bestMatchScore = int.MaxValue;
        bool bestMatchIsAmbiguous = false;
        foreach (FunctionSignature candidate in arityMatches)
        {
            int? candidateScore = this.ScoreOverload(candidate, argumentTypes, argumentElementTypes, argumentPointeeTypes);
            if (candidateScore is null)
            {
                continue;
            }

            if (bestMatchSignature is null || candidateScore < bestMatchScore)
            {
                bestMatchSignature = candidate;
                bestMatchScore = candidateScore.Value;
                bestMatchIsAmbiguous = false;
            }
            else if (candidateScore == bestMatchScore)
            {
                bestMatchIsAmbiguous = true;
            }
        }

        if (bestMatchSignature is null)
        {
            this.ReportNoMatchingOverload(functionIdentifier.Name, arityMatches, argumentTypes, argumentElementTypes, argumentPointeeTypes, callArguments, node.Span);
            return null;
        }

        if (bestMatchIsAmbiguous)
        {
            this.Error(
                $"Call to function '{functionIdentifier.Name}' is ambiguous between {arityMatches.Count} overloads.",
                node.Span);

            return null;
        }

        isVoid = bestMatchSignature.ReturnType is null;
        if (bestMatchSignature.ReturnArrayElementType is not null)
        {
            this.expressionElementTypes[node] = bestMatchSignature.ReturnArrayElementType.Value;
        }

        if (bestMatchSignature.ReturnPointeeType is not null)
        {
            this.expressionPointeeTypes[node] = bestMatchSignature.ReturnPointeeType.Value;
        }

        return bestMatchSignature.ReturnType;
    }

    /// <summary>
    /// Scores how well a candidate overload matches a call already-inferred argument types.
    /// </summary>
    /// <param name="candidate">The candidate signature, already known to have the right parameter count.</param>
    /// <param name="argumentTypes">The inferred type of each call argument, in order; <c>null</c> for an argument whose type could not be inferred.</param>
    /// <param name="argumentElementTypes">The array element type of each call argument that is an array, <c>null</c> for any other argument, or for an array argument whose operand was already rejected with a reported error.</param>
    /// <param name="argumentPointeeTypes">The pointee type of each call argument that is a pointer, <c>null</c> for any other argument, or for a pointer argument whose operand was already rejected with a reported error.</param>
    /// <returns>
    /// The total widening distance across all parameters, zero for an exact match, or <c>null</c> if any
    /// parameter rejects its argument outright.
    /// </returns>
    /// <remarks>
    /// An argument whose type could not be inferred, for example an undeclared identifier already reported
    /// elsewhere, is skipped rather than counted against or in favour of the candidate: it carries no
    /// information either way, and penalising it would make an unrelated error cascade into a spurious
    /// no-matching-overload or ambiguous-call diagnostic here as well.  The same applies to an array argument
    /// with no element type, which only happens after an error has already been reported for it.  Every other
    /// array element type must match the parameter exactly,
    /// with no numeric widening, because arrays are shared by reference and a write through the callee must
    /// preserve the element type the caller declared.  A pointer argument must likewise match the parameter
    /// pointee type exactly, for the same reason a write through the pointer must preserve its target type.
    /// </remarks>
    private int? ScoreOverload(FunctionSignature candidate, IReadOnlyList<LiteralType?> argumentTypes, IReadOnlyList<LiteralType?> argumentElementTypes, IReadOnlyList<LiteralType?> argumentPointeeTypes)
    {
        int score = 0;
        for (int i = 0; i < candidate.ParameterTypes.Count; i++)
        {
            LiteralType? argumentType = argumentTypes[i];
            if (argumentType is null)
            {
                continue;
            }

            LiteralType parameterType = candidate.ParameterTypes[i];
            if (parameterType == argumentType.Value)
            {
                if (parameterType == LiteralType.Array && !InnerTypesAgree(candidate.GetParameterArrayElementType(i), argumentElementTypes[i]))
                {
                    return null;
                }

                if (parameterType == LiteralType.Pointer && !InnerTypesAgree(candidate.GetParameterPointeeType(i), argumentPointeeTypes[i]))
                {
                    return null;
                }

                continue;
            }

            if (!this.IsAssignableFrom(parameterType, argumentType.Value))
            {
                return null;
            }

            score += Math.Abs(IndexOfNumericWidening(argumentType.Value) - IndexOfNumericWidening(parameterType));
        }

        return score;
    }

    /// <summary>
    /// Reports a diagnostic for a call that matched no overload by argument type, after arity had already narrowed
    /// the overload set to at least one candidate.
    /// </summary>
    /// <param name="functionName">The called function name, for the diagnostic message.</param>
    /// <param name="arityMatches">The overloads that matched the call argument count.</param>
    /// <param name="argumentTypes">The inferred type of each call argument, in order.</param>
    /// <param name="argumentElementTypes">The array element type of each array argument, <c>null</c> for any other argument, or for an array argument whose operand was already rejected with a reported error.</param>
    /// <param name="argumentPointeeTypes">The pointee type of each pointer argument, <c>null</c> for any other argument or one whose operand was already rejected with a reported error.</param>
    /// <param name="callArguments">The call argument expressions, in order, used only for their source spans.</param>
    /// <param name="span">The call source span, used when there is more than one arity-matching overload.</param>
    /// <remarks>
    /// With exactly one arity-matching candidate, this reproduces the same per-argument diagnostics a
    /// non-overloaded call has always reported, naming the single expected type.  With more than one, naming
    /// a single expected type per argument would be misleading, so a single overload-level diagnostic is
    /// reported instead.
    /// </remarks>
    private void ReportNoMatchingOverload(
        string functionName,
        IReadOnlyList<FunctionSignature> arityMatches,
        IReadOnlyList<LiteralType?> argumentTypes,
        IReadOnlyList<LiteralType?> argumentElementTypes,
        IReadOnlyList<LiteralType?> argumentPointeeTypes,
        IReadOnlyList<Expression> callArguments,
        SourceSpan span)
    {
        if (arityMatches.Count == 1)
        {
            FunctionSignature signature = arityMatches[0];
            for (int i = 0; i < signature.ParameterTypes.Count; i++)
            {
                LiteralType? argumentType = argumentTypes[i];
                if (argumentType is not null && !this.IsAssignableFrom(signature.ParameterTypes[i], argumentType.Value))
                {
                    this.Error(
                        $"Argument {i + 1} of '{functionName}' expects {TypeName(signature.ParameterTypes[i])}, got {TypeName(argumentType.Value)}.",
                        callArguments[i].Span);
                }
                else if (argumentType == LiteralType.Pointer
                    && signature.ParameterTypes[i] == LiteralType.Pointer
                    && !InnerTypesAgree(signature.GetParameterPointeeType(i), argumentPointeeTypes[i]))
                {
                    this.Error(
                        $"Argument {i + 1} of '{functionName}' expects {PointerTypeName(signature.GetParameterPointeeType(i)!.Value)}, got {PointerTypeName(argumentPointeeTypes[i]!.Value)}.",
                        callArguments[i].Span);
                }
                else if (argumentType == LiteralType.Array
                    && signature.ParameterTypes[i] == LiteralType.Array
                    && !InnerTypesAgree(signature.GetParameterArrayElementType(i), argumentElementTypes[i]))
                {
                    this.Error(
                        $"Argument {i + 1} of '{functionName}' expects {ArrayTypeName(signature.GetParameterArrayElementType(i)!.Value)}, got {ArrayTypeName(argumentElementTypes[i]!.Value)}.",
                        callArguments[i].Span);
                }
            }

            return;
        }

        this.Error($"No overload of function '{functionName}' matches the given argument types.", span);
    }

    /// <summary>
    /// Resolves a <c>SUMMON</c> call target, bare or namespace-qualified, to its overload set.
    /// </summary>
    /// <param name="functionName">The name to resolve.</param>
    /// <param name="span">The source span of the call, used for diagnostics.</param>
    /// <returns>The resolved overload set, or <c>null</c> if it could not be resolved.</returns>
    /// <remarks>
    /// <para>
    /// A name containing <c>.</c> was produced by a fully-qualified <c>SUMMON</c> target and is looked up
    /// directly, since <c>.</c> never appears in a bare Topsy Turvy identifier.
    /// </para>
    /// <para>
    /// A bare name is resolved in tiers, the first tier with at least one match winning:
    /// * The entry programme namespace (<see cref="entryNamespace"/>).
    /// * Then each namespace opened with <c>PRAY RECOGNISE</c> in <see cref="openNamespaces"/>.
    ///     * Two or more namespaces matching here is an ambiguous reference.
    /// * Then finally the global (non-namespaced) overload set.
    /// </para>
    /// <para>
    /// This tiered lookup resolves a name to a namespace, not to a specific overload: once a tier overload
    /// set is chosen, <see cref="InferSummon"/> resolves the specific overload within it by argument type.
    /// </para>
    /// <para>
    /// An unresolved name emits an <c>Error</c> diagnostic itself, unlike most <c>Infer*</c> methods in
    /// this class, since a missing <c>SemanticModel</c> function signature carries no other diagnostic
    /// path back to the caller.
    /// </para>
    /// </remarks>
    private IReadOnlyList<FunctionSignature>? ResolveFunctionOverloads(string functionName, SourceSpan span)
    {
        if (functionName.Contains('.'))
        {
            IReadOnlyList<FunctionSignature> qualifiedMatches = this.model.GetFunctionSignatures(functionName);
            if (qualifiedMatches.Count == 0)
            {
                this.Error($"Function '{functionName}' is not defined.", span);
                return null;
            }

            return qualifiedMatches;
        }

        if (this.entryNamespace is not null)
        {
            IReadOnlyList<FunctionSignature> sameNamespaceMatches = this.model.GetFunctionSignatures(QualifyName(this.entryNamespace, functionName));
            if (sameNamespaceMatches.Count > 0)
            {
                return sameNamespaceMatches;
            }
        }

        List<string> matchedNamespaces = [];
        IReadOnlyList<FunctionSignature>? openNamespaceMatches = null;
        foreach (string openNamespace in this.openNamespaces)
        {
            IReadOnlyList<FunctionSignature> candidate = this.model.GetFunctionSignatures(QualifyName(openNamespace, functionName));
            if (candidate.Count > 0)
            {
                matchedNamespaces.Add(openNamespace);
                openNamespaceMatches = candidate;
            }
        }

        if (matchedNamespaces.Count > 1)
        {
            string namespaceList = string.Join("', '", matchedNamespaces.OrderBy(static name => name, StringComparer.Ordinal));
            this.Error(
                $"Function '{functionName}' is ambiguous between namespaces '{namespaceList}'; please use a fully-qualified name.",
                span);

            return null;
        }

        if (openNamespaceMatches is not null)
        {
            return openNamespaceMatches;
        }

        IReadOnlyList<FunctionSignature> globalMatches = this.model.GetFunctionSignatures(functionName);
        if (globalMatches.Count == 0)
        {
            this.Error($"Function '{functionName}' is not defined.", span);
            return null;
        }

        return globalMatches;
    }

    /// <summary>
    /// Infers the type of a ternary expression node based on its condition and arm types.
    /// </summary>
    /// <param name="node">The ternary expression node to infer the type of.</param>
    /// <returns>The inferred type of the ternary expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferTernary(TernaryExpressionNode node)
    {
        LiteralType? conditionType = this.EvaluateExpression(node.Condition, out bool conditionIsVoid);
        if (conditionIsVoid)
        {
            this.Error("Ternary condition must be DECREE, got void.", node.Condition.Span);
        }
        else if (conditionType is not null && conditionType.Value != LiteralType.Boolean)
        {
            this.Error(
                $"Ternary condition must be DECREE, got {TypeName(conditionType.Value)}.",
                node.Condition.Span);
        }

        LiteralType? trueType = this.EvaluateExpression(node.TrueValue, out bool trueIsVoid);
        LiteralType? falseType = this.EvaluateExpression(node.FalseValue, out bool falseIsVoid);
        if (trueIsVoid || falseIsVoid)
        {
            this.Error("Ternary arm cannot be void.", node.Span);
            return null;
        }

        if (trueType is null || falseType is null)
        {
            return trueType ?? falseType;
        }

        if (!this.AreCompatible(trueType.Value, falseType.Value))
        {
            this.Error(
                $"Ternary arms have incompatible types: {TypeName(trueType.Value)} and {TypeName(falseType.Value)}.",
                node.Span);

            return null;
        }

        if (trueType.Value == LiteralType.Array && falseType.Value == LiteralType.Array)
        {
            LiteralType? trueElementType = this.InferArrayElementType(node.TrueValue);
            LiteralType? falseElementType = this.InferArrayElementType(node.FalseValue);
            if (trueElementType is not null && falseElementType is not null && trueElementType != falseElementType)
            {
                this.Error(
                    $"Ternary arms have incompatible types: {ArrayTypeName(trueElementType.Value)} and {ArrayTypeName(falseElementType.Value)}.",
                    node.Span);

                return null;
            }

            if ((trueElementType ?? falseElementType) is LiteralType elementType)
            {
                this.expressionElementTypes[node] = elementType;
            }
        }

        if (trueType.Value == LiteralType.Pointer && falseType.Value == LiteralType.Pointer)
        {
            LiteralType? truePointeeType = this.InferPointeeType(node.TrueValue);
            LiteralType? falsePointeeType = this.InferPointeeType(node.FalseValue);
            if (truePointeeType is not null && falsePointeeType is not null && truePointeeType != falsePointeeType)
            {
                this.Error(
                    $"Ternary arms have incompatible types: {PointerTypeName(truePointeeType.Value)} and {PointerTypeName(falsePointeeType.Value)}.",
                    node.Span);

                return null;
            }

            if ((truePointeeType ?? falsePointeeType) is LiteralType pointeeType)
            {
                this.expressionPointeeTypes[node] = pointeeType;
            }
        }

        return Widen(trueType.Value, falseType.Value);
    }

    /// <summary>
    /// Infers the type of an array length expression node and checks that its operand is an array or a string.
    /// </summary>
    /// <param name="node">The array length expression node to infer the type of.</param>
    /// <returns>The integer length type, or <c>null</c> when the operand is not declared.</returns>
    private LiteralType? InferArrayLength(ArrayLengthNode node)
    {
        LiteralType? targetType = this.LookupSymbol(node.ArrayName);
        if (targetType is null)
        {
            this.Error($"'{node.ArrayName}' is not declared.", node.Span);
            return null;
        }

        if (targetType.Value is not (LiteralType.Array or LiteralType.String))
        {
            this.Error(
                $"RECKONING OF requires an array or a YARN, got {TypeName(targetType.Value)}.",
                node.Span);
        }

        return LiteralType.Integer;
    }

    /// <summary>
    /// Infers the array element type of an expression already evaluated by <see cref="EvaluateExpression(Expression, out bool)"/>.
    /// </summary>
    /// <param name="expression">The expression, which must already have been evaluated.</param>
    /// <returns>
    /// The element type of an array variable, a <c>SUMMON</c> of a function returning an array, or a ternary of
    /// arrays.  <c>null</c> only when the expression is not an array or one of its operands already failed to
    /// type-check, in which case an error has been reported and callers skip the comparison rather than cascade.
    /// </returns>
    private LiteralType? InferArrayElementType(Expression expression) =>
        expression switch
        {
            IdentifierNode identifier => this.LookupArrayElementType(identifier.Name),
            _ when this.expressionElementTypes.TryGetValue(expression, out LiteralType elementType) => elementType,
            _ => null
        };

    /// <summary>
    /// Infers the type of an array index expression node based on the index type and the array element type.
    /// </summary>
    /// <param name="node">The array index expression node to infer the type of.</param>
    /// <returns>The inferred type of the array index expression node, or <c>null</c> if the type cannot be determined.</returns>
    private LiteralType? InferArrayIndex(ArrayIndexNode node)
    {
        LiteralType? indexType = this.EvaluateExpression(node.Index, out bool indexIsVoid);
        if (indexIsVoid)
        {
            this.Error("Array index must be an integer type, got void.", node.Index.Span);
        }
        else if (indexType is not null && !IntegerTypes.Contains(indexType.Value))
        {
            this.Error($"Array index must be an integer type, got {TypeName(indexType.Value)}.", node.Index.Span);
        }

        LiteralType? targetType = this.LookupSymbol(node.ArrayName);
        if (targetType == LiteralType.String)
        {
            return LiteralType.Char;
        }

        return this.LookupArrayElementType(node.ArrayName);
    }

    /// <summary>
    /// Infers the type of an address-of expression node.
    /// </summary>
    /// <remarks>
    /// Checks only that the target variable is declared.  The pointee type of the resulting pointer is recorded in
    /// <see cref="expressionPointeeTypes"/> for the surrounding check, such as a declaration, an assignment or a
    /// function argument, to compare against the type it expects.
    /// </remarks>
    /// <param name="node">The address-of expression node to infer the type of.</param>
    /// <returns><see cref="LiteralType.Pointer"/>, or <c>null</c> if the target variable is not declared.</returns>
    private LiteralType? InferAddressOf(AddressOfExpressionNode node)
    {
        if (this.LookupSymbol(node.VariableName) is null)
        {
            this.Error($"'{node.VariableName}' is not declared.", node.Span);
            return null;
        }

        LiteralType? pointeeType = this.ResolveAddressOfPointee(node);
        if (pointeeType is not null)
        {
            this.expressionPointeeTypes[node] = pointeeType.Value;
        }

        return LiteralType.Pointer;
    }

    /// <summary>
    /// Resolves the pointee type an address-of expression would produce, without reporting any error.
    /// </summary>
    /// <param name="node">The address-of expression.</param>
    /// <returns>
    /// The element type for an array, <c>STITCH</c> for a <c>YARN</c>, or the variable own type otherwise;
    /// <c>null</c> when the variable is undeclared or an array whose element type was already rejected.
    /// </returns>
    private LiteralType? ResolveAddressOfPointee(AddressOfExpressionNode node)
    {
        LiteralType? targetType = this.LookupSymbol(node.VariableName);
        return targetType switch
        {
            LiteralType.Array => this.LookupArrayElementType(node.VariableName),
            LiteralType.String => LiteralType.Char,
            _ => targetType
        };
    }

    /// <summary>
    /// Infers the pointee type of an expression already evaluated by <see cref="EvaluateExpression(Expression, out bool)"/>.
    /// </summary>
    /// <param name="expression">The expression, which must already have been evaluated.</param>
    /// <returns>
    /// The pointee type of a pointer variable, an address-of expression, pointer arithmetic, a <c>SUMMON</c> of a
    /// function returning a pointer, or a ternary of pointers.  <c>null</c> only when the expression is not a
    /// pointer or one of its operands already failed to type-check, in which case an error has been reported and
    /// callers skip the comparison rather than cascade.
    /// </returns>
    private LiteralType? InferPointeeType(Expression expression) =>
        expression switch
        {
            IdentifierNode identifier => this.LookupPointerPointeeType(identifier.Name),
            _ when this.expressionPointeeTypes.TryGetValue(expression, out LiteralType pointeeType) => pointeeType,
            _ => null
        };

    /// <summary>
    /// Infers the type of a pointer dereference expression node.
    /// </summary>
    /// <param name="node">The dereference expression node to infer the type of.</param>
    /// <returns>The declared pointee type of the pointer, or <c>null</c> if the pointer variable is not declared or is not a pointer.</returns>
    private LiteralType? InferDereference(DereferenceExpressionNode node)
    {
        LiteralType? declaredType = this.LookupSymbol(node.PointerName);
        if (declaredType is null)
        {
            this.Error($"'{node.PointerName}' is not declared.", node.Span);
            return null;
        }

        if (declaredType.Value != LiteralType.Pointer)
        {
            this.Error($"'{node.PointerName}' is not a pointer.", node.Span);
            return null;
        }

        return this.LookupPointerPointeeType(node.PointerName);
    }

    /// <summary>
    /// Pushes a new scope frame onto the scope stack.
    /// </summary>
    /// <remarks>
    /// Creates a new variable/parameter scope for the current block of code.
    /// </remarks>
    private void PushScope()
    {
        this.scopeStack.Push(new(StringComparer.Ordinal));
        this.arrayElementTypeStack.Push(new(StringComparer.Ordinal));
        this.pointerPointeeTypeStack.Push(new(StringComparer.Ordinal));
    }

    /// <summary>
    /// Pops the current scope frame from the scope stack.
    /// </summary>
    private void PopScope()
    {
        this.scopeStack.Pop();
        this.arrayElementTypeStack.Pop();
        this.pointerPointeeTypeStack.Pop();
    }

    /// <summary>
    /// Declares the element type of an array variable in the current scope frame.
    /// </summary>
    /// <param name="name">The name of the array variable.</param>
    /// <param name="elementType">The element type of the array.</param>
    private void DeclareArrayElementType(string name, LiteralType elementType)
    {
        if (this.arrayElementTypeStack.Count > 0)
        {
            this.arrayElementTypeStack.Peek()[name] = elementType;
        }
    }

    /// <summary>
    /// Looks up the declared element type of an array variable in the current scope stack.
    /// </summary>
    /// <param name="name">The name of the array variable.</param>
    /// <returns>The declared element type of the array variable, or <c>null</c> if not found.</returns>
    private LiteralType? LookupArrayElementType(string name)
    {
        foreach (Dictionary<string, LiteralType> frame in this.arrayElementTypeStack)
        {
            if (frame.TryGetValue(name, out LiteralType type))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>
    /// Declares the pointee type of a pointer variable in the current scope frame.
    /// </summary>
    /// <param name="name">The name of the pointer variable.</param>
    /// <param name="pointeeType">The pointee type of the pointer.</param>
    private void DeclarePointerPointeeType(string name, LiteralType pointeeType)
    {
        if (this.pointerPointeeTypeStack.Count > 0)
        {
            this.pointerPointeeTypeStack.Peek()[name] = pointeeType;
        }
    }

    /// <summary>
    /// Looks up the declared pointee type of a pointer variable in the current scope stack.
    /// </summary>
    /// <param name="name">The name of the pointer variable.</param>
    /// <returns>The declared pointee type of the pointer variable, or <c>null</c> if not found.</returns>
    private LiteralType? LookupPointerPointeeType(string name)
    {
        foreach (Dictionary<string, LiteralType> frame in this.pointerPointeeTypeStack)
        {
            if (frame.TryGetValue(name, out LiteralType type))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>
    /// Declares a symbol in the current scope frame.
    /// </summary>
    /// <param name="name">The name of the symbol.</param>
    /// <param name="type">The type of the symbol.</param>
    private void DeclareSymbol(string name, LiteralType type)
    {
        if (this.scopeStack.Count > 0)
        {
            this.scopeStack.Peek()[name] = type;
        }

        this.model.SetSymbolType(name, type);
    }

    /// <summary>
    /// Looks up the declared type of a symbol in the current scope stack.
    /// </summary>
    /// <param name="name">The name of the symbol.</param>
    /// <returns>The declared type of the symbol, or <c>null</c> if not found.</returns>
    private LiteralType? LookupSymbol(string name)
    {
        foreach (Dictionary<string, LiteralType> scope in this.scopeStack)
        {
            if (scope.TryGetValue(name, out LiteralType type))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>
    /// Determines whether a value of a specified type can be assigned to a variable or slot declared as the specified declared type.
    /// </summary>
    /// <param name="declaredType">The declared type of the variable or slot.</param>
    /// <param name="valueType">The type of the value being assigned.</param>
    /// <remarks>
    /// NAUGHT can only be assigned to YARN variables, arrays, or pointers.  Numeric types are compatible if
    /// widening applies.  All other mismatches are type errors.
    /// </remarks>
    /// <returns><c>true</c> if the value can be assigned, otherwise, <c>false</c>.</returns>
    private bool IsAssignableFrom(LiteralType declaredType, LiteralType valueType)
    {
        if (valueType == LiteralType.Null)
        {
            return declaredType == LiteralType.String || declaredType == LiteralType.Array || declaredType == LiteralType.Pointer;
        }

        if (declaredType == valueType)
        {
            return true;
        }

        if (NumericTypes.Contains(declaredType) && NumericTypes.Contains(valueType))
        {
            return IndexOfNumericWidening(declaredType) <= IndexOfNumericWidening(valueType);
        }

        return false;
    }

    /// <summary>
    /// Determines if two types are compatible for comparison or assignment purposes.
    /// </summary>
    /// <remarks>
    /// A pointer is additionally considered compatible with <see cref="LiteralType.Null"/> so that an unassigned
    /// pointer can be checked with <c>ALIKE NAUGHT</c> or <c>UNLIKE NAUGHT</c>; there is no dedicated is-null
    /// construct in the language.
    /// </remarks>
    private bool AreCompatible(LiteralType a, LiteralType b)
    {
        if (a == b)
        {
            return true;
        }

        if ((a == LiteralType.Pointer && b == LiteralType.Null) || (a == LiteralType.Null && b == LiteralType.Pointer))
        {
            return true;
        }

        return NumericTypes.Contains(a) && NumericTypes.Contains(b);
    }

    /// <summary>
    /// Returns the wider of two numeric types, according to the defined widening order.
    /// </summary>
    /// <param name="a">The first numeric type.</param>
    /// <param name="b">The second numeric type.</param>
    /// <returns>The wider of the two numeric types.</returns>
    private static LiteralType Widen(LiteralType a, LiteralType b)
    {
        int indexA = IndexOfNumericWidening(a);
        int indexB = IndexOfNumericWidening(b);
        return indexA <= indexB
            ? a
            : b;
    }

    /// <summary>
    /// Returns the index of a numeric type in the defined widening order.
    /// </summary>
    /// <param name="type">The numeric type.</param>
    /// <returns>The index of the numeric type in the widening order.</returns>
    private static int IndexOfNumericWidening(LiteralType type)
    {
        for (int i = 0; i < NumericWideningOrder.Length; i++)
        {
            if (NumericWideningOrder[i] == type)
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    /// <summary>
    /// Infers the type of a literal value based on its runtime type.
    /// </summary>
    /// <param name="value">The literal value.</param>
    /// <returns>The inferred literal type, or null if the type cannot be inferred.</returns>
    private static LiteralType? InferLiteralValueType(object? value)
    {
        return value switch
        {
            int => LiteralType.Integer,
            long => LiteralType.Long,
            short => LiteralType.Short,
            sbyte => LiteralType.SignedByte,
            uint => LiteralType.UnsignedInteger,
            ulong => LiteralType.UnsignedLong,
            ushort => LiteralType.UnsignedShort,
            byte => LiteralType.Byte,
            double => LiteralType.Double,
            float => LiteralType.Single,
            bool => LiteralType.Boolean,
            string => LiteralType.String,
            char => LiteralType.Char,
            _ => null
        };
    }

    /// <summary>
    /// Determines whether two array element types, or two pointer pointee types, are compatible for passing, returning or assigning an array or pointer.
    /// </summary>
    /// <param name="expected">The declared element or pointee type, or <c>null</c> when its declaration was already rejected.</param>
    /// <param name="actual">The inferred element or pointee type of the array or pointer being supplied, or <c>null</c> when an operand was already rejected.</param>
    /// <returns><c>true</c> when both are the same type, or when either is <c>null</c> because an error was already reported, otherwise <c>false</c>.</returns>
    private static bool InnerTypesAgree(LiteralType? expected, LiteralType? actual) =>
        expected is null ||
        actual is null ||
        expected == actual;

    /// <summary>
    /// Returns the Topsy Turvy type annotation for a pointer with a given pointee type.
    /// </summary>
    /// <param name="pointeeType">The pointee type.</param>
    /// <returns>The keyword phrase, for example <c>GALLERY PICTURE OF PEER</c>.</returns>
    private static string PointerTypeName(LiteralType pointeeType) =>
        $"{Keywords.TypeNames.GalleryPictureOf} {TypeName(pointeeType)}";

    /// <summary>
    /// Returns the Topsy Turvy type annotation for an array with a given element type.
    /// </summary>
    /// <param name="elementType">The array element type.</param>
    /// <returns>The keyword phrase, for example <c>LITTLE LIST OF PEER</c>.</returns>
    private static string ArrayTypeName(LiteralType elementType) =>
        $"{Keywords.TypeNames.LittleListOf} {TypeName(elementType)}";

    /// <summary>
    /// Returns the Topsy Turvy keyword for a given literal type.
    /// </summary>
    /// <param name="type">The literal type.</param>
    /// <returns>The Topsy Turvy keyword for the literal type.</returns>
    private static string TypeName(LiteralType type) => type switch
    {
        LiteralType.Integer => Keywords.TypeNames.Peer,
        LiteralType.Long => Keywords.TypeNames.Chancellor,
        LiteralType.Short => Keywords.TypeNames.Pirate,
        LiteralType.SignedByte => Keywords.TypeNames.SausageRoll,
        LiteralType.UnsignedInteger => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.Peer}",
        LiteralType.UnsignedLong => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.Chancellor}",
        LiteralType.UnsignedShort => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.Pirate}",
        LiteralType.Byte => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.SausageRoll}",
        LiteralType.Double => Keywords.TypeNames.Fathom,
        LiteralType.Single => Keywords.TypeNames.Foot,
        LiteralType.String => Keywords.TypeNames.Yarn,
        LiteralType.Char => Keywords.TypeNames.Stitch,
        LiteralType.Boolean => Keywords.TypeNames.Decree,
        LiteralType.Null => Keywords.TypeNames.Naught,
        LiteralType.Array => Keywords.TypeNames.LittleListOf,
        LiteralType.Pointer => Keywords.TypeNames.GalleryPictureOf,
        _ => type.ToString()
    };

    /// <summary>
    /// Adds an error diagnostic to the diagnostics list.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="span">The source span where the error occurred.</param>
    private void Error(string message, SourceSpan span) =>
        this.diagnostics.Add(new Diagnostic(message, DiagnosticSeverity.Error, span));

    /// <summary>
    /// Adds a warning diagnostic to the diagnostics list.
    /// </summary>
    /// <param name="message">The warning message.</param>
    /// <param name="span">The source span where the warning occurred.</param>
    private void Warn(string message, SourceSpan span) =>
        this.diagnostics.Add(new Diagnostic(message, DiagnosticSeverity.Warning, span));
}
