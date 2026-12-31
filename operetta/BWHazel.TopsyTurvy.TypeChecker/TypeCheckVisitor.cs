using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Ast.Types;
using BWHazel.TopsyTurvy.Bindings;
using BWHazel.TopsyTurvy.Parser;
using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.TypeChecker;

/// <summary>
/// Performs a two-pass type check over a Topsy Turvy programme AST and builds the <see cref="SemanticModel"/>.
/// </summary>
/// <remarks>
/// <para>
/// Pass 1 collects all <see cref="FunctionDefinitionNode"/> signatures, including nested ones, before any
/// expression is type-checked.  This allows forward references where a function can be called before its
/// definition in source order.
/// </para>
/// <para>
/// Pass 2 walks every statement and expression, tracking a variable-scope stack and the current function return
/// type.  Type errors are emitted as <see cref="DiagnosticSeverity.Error"/> diagnostics.  Warnings, e.g. discarded
/// return values, are <see cref="DiagnosticSeverity.Warning"/>.
/// </para>
/// <para>
/// Every expression evaluates to one <see cref="TopsyTurvyType"/>, and the rules for comparing and assigning
/// those types are in <see cref="TypeRules"/>.  An expression which cannot be typed evaluates to
/// <see cref="ErrorType"/>, which those rules accept, so that a single mistake is reported once.
/// </para>
/// </remarks>
internal sealed class TypeCheckVisitor
{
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
    /// A stack of scope frames, each mapping variable and parameter names to their declared <see cref="TopsyTurvyType"/>.
    /// </summary>
    /// <remarks>
    /// A new frame is pushed when entering any block (function body, conditional branch, loop body, try/catch block)
    /// and popped when leaving it.  Walking the stack top-to-bottom replicates the language scope-chain lookup:
    /// innermost scope wins, outermost checked last.
    /// </remarks>
    private readonly Stack<Dictionary<string, TopsyTurvyType>> scopeStack = new();

    /// <summary>
    /// A stack of the declared return types of the functions being checked.
    /// </summary>
    /// <remarks>
    /// <see cref="VoidType"/> at the top indicates the current function is void (declared without <c>TO FIND</c>).
    /// A new entry is pushed when <see cref="CheckFunctionDefinition"/> enters a function body and popped when it
    /// leaves, allowing <see cref="CheckReturn"/> to validate <c>AND SO I FIND</c> return values and to reject
    /// <c>MY DUTY IS PREMATURELY DISCHARGED.</c> inside typed functions.
    /// </remarks>
    private readonly Stack<TopsyTurvyType> functionReturnTypeStack = new();

    /// <summary>
    /// Runs both passes over the programme and returns the type-check result.
    /// </summary>
    /// <param name="program">The programme to check.</param>
    /// <param name="sourceFileResolver">An optional delegate that resolves an import filename to its source text, <c>null</c> to leave imported functions unresolved.</param>
    /// <param name="externalFunctions">The catalogue of external functions available to <c>SUMMON</c>, defaulting to <see cref="BindingCatalogue.Default"/>.</param>
    /// <returns>The populated <see cref="TypeCheckResult"/>.</returns>
    internal TypeCheckResult Visit(ProgramNode program, Func<string, string?>? sourceFileResolver = null, BindingCatalogue? externalFunctions = null)
    {
        Dictionary<string, TopsyTurvyType> rootScope = new(StringComparer.Ordinal)
        {
            [Keywords.SpecialNames.TheProps] = new ArrayType(new ScalarType(LiteralType.String))
        };

        this.scopeStack.Push(rootScope);

        this.entryNamespace = this.FindNamespaceDeclaration(program.Statements);
        if (sourceFileResolver is not null)
        {
            foreach (ImportedSourceFile imported in ImportLoader.CollectImports(program, sourceFileResolver).Files)
            {
                this.CollectFunctionSignatures(imported.Program.Statements, this.FindNamespaceDeclaration(imported.Program.Statements));
            }
        }

        this.CollectFunctionSignatures(program.Statements, namespacePrefix: this.entryNamespace);
        this.SeedExternalFunctionSignatures(externalFunctions ?? BindingCatalogue.Default);
        this.CheckStatements(program.Statements);

        this.scopeStack.Pop();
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
                functionDescriptor.ReturnType ?? new VoidType());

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
    /// Walks the AST to collect all function signatures, including nested functions, and stores them in the <see cref="SemanticModel"/>.
    /// </summary>
    /// <param name="statements">The list of statements to process.</param>
    /// <param name="namespacePrefix">
    /// The dot-joined namespace path every function signature collected from <paramref name="statements"/>
    /// is qualified with, or <c>null</c> for the global namespace.  A nested function definition inherits
    /// the same prefix as its enclosing statement list, since a namespace declaration cannot itself be
    /// nested inside a function body.
    /// </param>
    /// <remarks>
    /// Functions from imported files are collected by calling this once per file, since
    /// <see cref="ImportLoader"/> has already loaded every import, however deeply nested.
    /// </remarks>
    private void CollectFunctionSignatures(IReadOnlyList<Statement> statements, string? namespacePrefix)
    {
        foreach (Statement statement in statements)
        {
            if (statement is FunctionDefinitionNode function)
            {
                FunctionSignature signature = new(
                    [.. function.Parameters.Select(static parameter => TypeResolver.Resolve(parameter.TypeAnnotation))],
                    ResolveReturnType(function.ReturnTypeAnnotation));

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

                this.CollectFunctionSignatures(function.Body, namespacePrefix);
            }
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
            case ProgrammeReturnNode programmeReturn:
                this.CheckProgrammeReturn(programmeReturn);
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
                TopsyTurvyType expressionType = this.EvaluateExpression(expressionStatement.Expression);
                if (expressionType is not (ErrorType or VoidType))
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
        if (node.TypeAnnotation is ScalarTypeAnnotation { Kind: LiteralType.Null })
        {
            this.Error("AS A NAUGHT is not a valid type annotation.  A concrete type must be specified.", node.Span);
            return;
        }

        TopsyTurvyType declaredType = TypeResolver.Resolve(node.TypeAnnotation);
        this.DeclareSymbol(node.Name, declaredType);
        if (node.InitialValue is null)
        {
            return;
        }

        TopsyTurvyType valueType = this.EvaluateExpression(node.InitialValue);
        if (valueType is VoidType)
        {
            this.Error($"Cannot assign void to variable '{node.Name}' declared as {KeywordName(declaredType)}.", node.Span);
        }
        else if (!this.CheckAssignable(declaredType, node.InitialValue, valueType))
        {
            (string expected, string actual) = MismatchNames(declaredType, valueType);
            this.Error($"Cannot assign {actual} to variable '{node.Name}' declared as {expected}.", node.Span);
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
        if (node.TypeAnnotation.Element is ScalarTypeAnnotation { Kind: LiteralType.Null })
        {
            this.Error("A LITTLE LIST OF NAUGHT is not a valid array type.  A concrete element type must be specified.", node.Span);
            return;
        }

        if (node.SizeExpression is not null)
        {
            TopsyTurvyType sizeType = this.EvaluateExpression(node.SizeExpression);
            if (sizeType is VoidType)
            {
                this.Error("Array size must be an integer type, got void.", node.Span);
            }
            else if (sizeType is not ErrorType && !TypeRules.IsInteger(sizeType))
            {
                this.Error($"Array size must be an integer type, got {KeywordName(sizeType)}.", node.Span);
            }
        }

        TopsyTurvyType elementType = TypeResolver.Resolve(node.TypeAnnotation.Element);
        foreach (Expression initialValue in node.InitialValues)
        {
            TopsyTurvyType initialValueType = this.EvaluateExpression(initialValue);
            if (initialValueType is VoidType)
            {
                this.Error(
                    $"Cannot use void as an element of array '{node.Name}' declared as {KeywordName(elementType)}.",
                    initialValue.Span);
            }
            else if (!this.CheckAssignable(elementType, initialValue, initialValueType))
            {
                this.Error(
                    $"Cannot use {KeywordName(initialValueType)} as an element of array '{node.Name}' declared as {KeywordName(elementType)}.",
                    initialValue.Span);
            }
        }

        this.DeclareSymbol(node.Name, new ArrayType(elementType));
    }

    /// <summary>
    /// Checks a pointer declaration for type correctness.
    /// </summary>
    /// <remarks>
    /// The <see cref="LiteralType.Null"/> check here rejects <c>NAUGHT</c> as the declared pointee <em>type</em>
    /// (<c>GALLERY PICTURE OF NAUGHT</c>), the same way <see cref="CheckDeclaration"/> and
    /// <see cref="CheckArrayDeclaration"/> reject it as a variable or element type: a pointee slot must name a
    /// concrete type.  This is unrelated to a pointer runtime <em>value</em> being <c>NAUGHT</c>, meaning
    /// unassigned, which remains valid and is permitted separately by <see cref="CheckPointerAssignmentValue"/>.
    /// </remarks>
    /// <param name="node">The pointer declaration node to check.</param>
    private void CheckPointerDeclaration(PointerDeclarationNode node)
    {
        if (node.TypeAnnotation.Pointee is ScalarTypeAnnotation { Kind: LiteralType.Null })
        {
            this.Error(
                $"A {Keywords.TypeNames.GalleryPictureOf} {Keywords.TypeNames.Naught} is not a valid pointer type.  A concrete pointee type must be specified.",
                node.Span);
            return;
        }

        PointerType declaredType = new(TypeResolver.Resolve(node.TypeAnnotation.Pointee));
        this.DeclareSymbol(node.Name, declaredType);

        if (node.InitialValue is not null)
        {
            this.CheckPointerAssignmentValue(declaredType.Pointee, node.InitialValue, node.Span);
        }
    }

    /// <summary>
    /// Checks a value being given to a pointer variable, from either a declaration or a later assignment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An address-of expression is checked for an exact pointee-type match against <paramref name="expectedPointeeType"/>
    /// via <see cref="CheckAddressOf"/>, and <c>NAUGHT</c> is always valid.  A literal value is a type error: a pointer
    /// variable is given a pointer only by <c>GALLERY PICTURE TO &lt;variable&gt;</c>, by copying another pointer of
    /// exactly the same pointee type, or by <c>NAUGHT</c>.
    /// </para>
    /// <para>
    /// The value expression is always walked, even when the outer form itself is rejected, so that errors nested
    /// inside it, such as an undeclared identifier, are still reported.
    /// </para>
    /// </remarks>
    /// <param name="expectedPointeeType">The declared pointee type of the pointer being assigned.</param>
    /// <param name="valueExpression">The value expression.</param>
    /// <param name="span">The span to report errors against.</param>
    private void CheckPointerAssignmentValue(TopsyTurvyType expectedPointeeType, Expression valueExpression, SourceSpan span)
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

        TopsyTurvyType valueType = this.EvaluateExpression(valueExpression);
        if (valueType is VoidType)
        {
            this.Error("Cannot assign void to a pointer variable.", span);
        }
        else if (valueType is PointerType pointer)
        {
            if (!TypeRules.Matches(expectedPointeeType, pointer.Pointee))
            {
                this.Error(
                    $"Cannot assign {pointer.DisplayName} to a pointer variable declared as {new PointerType(expectedPointeeType).DisplayName}.",
                    span);
            }
        }
        else if (valueType is not ErrorType)
        {
            this.Error($"Cannot assign {KeywordName(valueType)} to a pointer variable.", span);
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
    private void CheckAddressOf(AddressOfExpressionNode node, TopsyTurvyType expectedPointeeType)
    {
        TopsyTurvyType? targetType = this.LookupSymbol(node.VariableName);
        if (targetType is null)
        {
            this.Error($"'{node.VariableName}' is not declared.", node.Span);
            return;
        }

        TopsyTurvyType actualPointeeType = TypeRules.GetPointeeTypeForTarget(targetType);
        if (!TypeRules.Matches(expectedPointeeType, actualPointeeType))
        {
            this.Error(
                $"Cannot point a {Keywords.TypeNames.GalleryPictureOf} {KeywordName(expectedPointeeType)} at '{node.VariableName}' ({KeywordName(actualPointeeType)}).",
                node.Span);
        }
    }

    /// <summary>
    /// Checks an assignment statement for type correctness.
    /// </summary>
    /// <param name="node">The assignment node to check.</param>
    private void CheckAssignment(AssignmentNode node)
    {
        TopsyTurvyType? declaredType = this.LookupSymbol(node.Target);
        if (declaredType is PointerType pointer)
        {
            if (pointer.Pointee is ErrorType)
            {
                this.EvaluateExpression(node.Value);
            }
            else
            {
                this.CheckPointerAssignmentValue(pointer.Pointee, node.Value, node.Span);
            }

            return;
        }

        TopsyTurvyType valueType = this.EvaluateExpression(node.Value);
        if (declaredType is null)
        {
            this.Error($"'{node.Target}' is not declared.", node.Span);
            return;
        }

        if (valueType is VoidType)
        {
            this.Error($"Cannot assign void to '{node.Target}' (declared as {KeywordName(declaredType)}).", node.Span);
        }
        else if (!this.CheckAssignable(declaredType, node.Value, valueType))
        {
            (string expected, string actual) = MismatchNames(declaredType, valueType);
            this.Error($"Cannot assign {actual} to '{node.Target}' (declared as {expected}).", node.Span);
        }
    }

    /// <summary>
    /// Checks an array element assignment statement for type correctness.
    /// </summary>
    /// <param name="node">The array element assignment node to check.</param>
    private void CheckArrayElementAssignment(ArrayElementAssignmentNode node)
    {
        TopsyTurvyType indexType = this.EvaluateExpression(node.Index);
        TopsyTurvyType valueType = this.EvaluateExpression(node.Value);

        if (indexType is VoidType)
        {
            this.Error("Array index must be an integer type, got void.", node.Span);
        }
        else if (indexType is not ErrorType && !TypeRules.IsInteger(indexType))
        {
            this.Error($"Array index must be an integer type, got {KeywordName(indexType)}.", node.Span);
        }

        if (this.LookupSymbol(node.ArrayName) is not ArrayType { Element: not ErrorType } array)
        {
            return;
        }

        if (valueType is VoidType)
        {
            this.Error(
                $"Cannot assign void to element of array '{node.ArrayName}' declared as {KeywordName(array.Element)}.",
                node.Span);
        }
        else if (!this.CheckAssignable(array.Element, node.Value, valueType))
        {
            this.Error(
                $"Cannot assign {KeywordName(valueType)} to element of array '{node.ArrayName}' declared as {KeywordName(array.Element)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks a pointer write-through assignment statement for type correctness.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="CheckPointerAssignmentValue"/>, which governs re-pointing a pointer variable itself,
    /// this governs an ordinary write to the location the pointer already refers to, so it uses the same
    /// widening rules as any other assignment via <see cref="CheckAssignable"/>.
    /// </remarks>
    /// <param name="node">The dereference assignment node to check.</param>
    private void CheckDereferenceAssignment(DereferenceAssignmentNode node)
    {
        TopsyTurvyType? declaredType = this.LookupSymbol(node.PointerName);
        TopsyTurvyType valueType = this.EvaluateExpression(node.Value);

        if (declaredType is null)
        {
            this.Error($"'{node.PointerName}' is not declared.", node.Span);
            return;
        }

        if (declaredType is not PointerType pointer)
        {
            this.Error($"'{node.PointerName}' is not a pointer.", node.Span);
            return;
        }

        if (pointer.Pointee is ErrorType)
        {
            return;
        }

        if (valueType is VoidType)
        {
            this.Error(
                $"Cannot assign void through pointer '{node.PointerName}' declared as {Keywords.TypeNames.GalleryPictureOf} {KeywordName(pointer.Pointee)}.",
                node.Span);
        }
        else if (!this.CheckAssignable(pointer.Pointee, node.Value, valueType))
        {
            this.Error(
                $"Cannot assign {KeywordName(valueType)} through pointer '{node.PointerName}' declared as {Keywords.TypeNames.GalleryPictureOf} {KeywordName(pointer.Pointee)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks an input statement for type correctness.
    /// </summary>
    /// <param name="node">The input node to check.</param>
    private void CheckInput(InputNode node)
    {
        TopsyTurvyType? declaredType = this.LookupSymbol(node.Target);
        if (declaredType is null)
        {
            this.Error($"'{node.Target}' is not declared.", node.Span);
            return;
        }

        if (declaredType is not ScalarType { Kind: LiteralType.String })
        {
            this.Error(
                $"PRAY TELL can only target a YARN variable: '{node.Target}' is declared as {KeywordName(declaredType)}.",
                node.Span);
        }
    }

    /// <summary>
    /// Checks a throw statement for type correctness.
    /// </summary>
    /// <param name="node">The throw node to check.</param>
    private void CheckThrow(ThrowNode node)
    {
        TopsyTurvyType valueType = this.EvaluateExpression(node.Value);
        if (valueType is VoidType)
        {
            this.Error("A HIDEOUS CURSE ON requires a YARN value, got void.", node.Span);
        }
        else if (valueType is not (ErrorType or ScalarType { Kind: LiteralType.String }))
        {
            this.Error($"A HIDEOUS CURSE ON requires a YARN value, got {KeywordName(valueType)}.", node.Span);
        }
    }

    /// <summary>
    /// Checks that the exit code of a programme is a <c>PEER</c>.
    /// </summary>
    /// <remarks>
    /// A narrower integer type is accepted, as it widens to <c>PEER</c>.
    /// </remarks>
    /// <param name="node">The programme return node to check.</param>
    private void CheckProgrammeReturn(ProgrammeReturnNode node)
    {
        ScalarType peer = new(LiteralType.Integer);
        TopsyTurvyType valueType = this.EvaluateExpression(node.Value);
        if (valueType is VoidType)
        {
            this.Error($"The exit code of a programme must be {peer.DisplayName}, got void.", node.Span);
        }
        else if (!this.CheckAssignable(peer, node.Value, valueType))
        {
            this.Error($"The exit code of a programme must be {peer.DisplayName}, got {KeywordName(valueType)}.", node.Span);
        }
    }

    /// <summary>
    /// Checks a return statement for type correctness.
    /// </summary>
    /// <param name="node">The return node to check.</param>
    private void CheckReturn(ReturnNode node)
    {
        TopsyTurvyType currentReturnType = this.functionReturnTypeStack.Count > 0
            ? this.functionReturnTypeStack.Peek()
            : new VoidType();

        if (node.Value is null)
        {
            if (currentReturnType is not VoidType)
            {
                this.Error(
                    $"MY DUTY IS PREMATURELY DISCHARGED cannot appear in a function declared TO FIND {KeywordName(currentReturnType)}.",
                    node.Span);
            }

            return;
        }

        TopsyTurvyType valueType = this.EvaluateExpression(node.Value);
        if (this.functionReturnTypeStack.Count == 0)
        {
            this.Error("AND SO I FIND cannot appear outside a function.", node.Span);
        }
        else if (currentReturnType is VoidType)
        {
            this.Error("AND SO I FIND cannot appear in a void function (no TO FIND declared).", node.Span);
        }
        else if (valueType is VoidType)
        {
            this.Error($"Cannot return void from a function declared TO FIND {KeywordName(currentReturnType)}.", node.Span);
        }
        else if (!this.CheckAssignable(currentReturnType, node.Value, valueType))
        {
            (string expected, string actual) = MismatchNames(currentReturnType, valueType);
            this.Error($"Cannot return {actual} from a function declared TO FIND {expected}.", node.Span);
        }
    }

    /// <summary>
    /// Checks a conditional statement for type correctness.
    /// </summary>
    /// <param name="node">The conditional node to check.</param>
    private void CheckConditional(ConditionalNode node)
    {
        this.CheckCondition(node.Condition, "SHOULD IT TRANSPIRE THAT condition");

        this.PushScope();
        this.CheckStatements(node.TrueBlock);
        this.PopScope();

        foreach (ElseIfBranch elseIf in node.ElseIfs)
        {
            this.CheckCondition(elseIf.Condition, "OR, IF NOT, condition");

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
        TopsyTurvyType switchType = this.EvaluateExpression(node.Expression);
        if (switchType is VoidType)
        {
            this.Error("IN WHICH CAPACITY? expression cannot be void.", node.Span);
        }

        foreach (SwitchCase switchCase in node.Cases)
        {
            if (switchType is not (ErrorType or VoidType) && switchCase.Literal is not null)
            {
                this.CheckCaseLiteral(switchType, switchCase.Literal, node.Span);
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
            this.CheckCondition(node.Condition, "Loop condition");
        }

        this.PushScope();
        if (node.LoopVariable is not null)
        {
            this.DeclareSymbol(node.LoopVariable, new ScalarType(LiteralType.Integer));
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
        this.CheckCondition(node.Condition, "YEOMAN condition");

        this.PushScope();
        this.CheckStatements(node.ElseBlock);
        this.PopScope();
    }

    /// <summary>
    /// Checks an assert statement for type correctness.
    /// </summary>
    /// <param name="node">The assert node to check.</param>
    private void CheckAssert(AssertNode node)
    {
        this.CheckCondition(node.Condition, "THE LAW IS condition");

        TopsyTurvyType messageType = this.EvaluateExpression(node.ErrorMessage);
        if (messageType is VoidType)
        {
            this.Error("THE LAW IS error message must be YARN, got void.", node.ErrorMessage.Span);
        }
        else if (messageType is not (ErrorType or ScalarType { Kind: LiteralType.String }))
        {
            this.Error($"THE LAW IS error message must be YARN, got {KeywordName(messageType)}.", node.ErrorMessage.Span);
        }
    }

    /// <summary>
    /// Checks a try, catch and finally statement for type correctness.
    /// </summary>
    /// <param name="node">The try-catch node to check.</param>
    private void CheckTryCatch(TryCatchNode node)
    {
        this.PushScope();
        this.CheckStatements(node.TryBlock);
        this.PopScope();

        if (node.CatchBlock is not null)
        {
            this.PushScope();
            this.DeclareSymbol(node.CaughtValueName!, new ScalarType(LiteralType.String));
            this.CheckStatements(node.CatchBlock);
            this.PopScope();
        }

        if (node.FinallyBlock is not null)
        {
            this.PushScope();
            this.CheckStatements(node.FinallyBlock);
            this.PopScope();
            this.CheckNoJumpOutOfFinally(node.FinallyBlock, inLoop: false, inSwitch: false);
        }
    }

    /// <summary>
    /// Reports each statement which would transfer control out of a finally block.
    /// </summary>
    /// <remarks>
    /// A nested finally block is skipped, as it is checked in its own right.  A <c>THAT WILL DO.</c> may leave a
    /// switch as well as a loop, whereas a <c>ONCE MORE.</c> always needs a loop.
    /// </remarks>
    /// <param name="statements">The statements to search.</param>
    /// <param name="inLoop">Whether the statements are within a loop which is itself within the finally block.</param>
    /// <param name="inSwitch">Whether the statements are within a switch which is itself within the finally block.</param>
    private void CheckNoJumpOutOfFinally(IReadOnlyList<Statement> statements, bool inLoop, bool inSwitch)
    {
        foreach (Statement statement in statements)
        {
            switch (statement)
            {
                case ReturnNode or ProgrammeReturnNode:
                    this.Error("A return cannot appear in a DONT GO, block.", statement.Span);
                    break;
                case BreakNode when !inLoop && !inSwitch:
                    this.Error("THAT WILL DO. cannot leave a DONT GO, block.", statement.Span);
                    break;
                case ContinueNode when !inLoop:
                    this.Error("ONCE MORE. cannot leave a DONT GO, block.", statement.Span);
                    break;
                case ConditionalNode conditional:
                    this.CheckNoJumpOutOfFinally(conditional.TrueBlock, inLoop, inSwitch);
                    foreach (ElseIfBranch branch in conditional.ElseIfs)
                    {
                        this.CheckNoJumpOutOfFinally(branch.Block, inLoop, inSwitch);
                    }

                    this.CheckNoJumpOutOfFinally(conditional.ElseBlock, inLoop, inSwitch);
                    break;
                case SwitchNode switchNode:
                    foreach (SwitchCase switchCase in switchNode.Cases)
                    {
                        this.CheckNoJumpOutOfFinally(switchCase.Block, inLoop, inSwitch: true);
                    }

                    this.CheckNoJumpOutOfFinally(switchNode.DefaultBlock, inLoop, inSwitch: true);
                    break;
                case LoopNode loop:
                    this.CheckNoJumpOutOfFinally(loop.Body, inLoop: true, inSwitch);
                    break;
                case GuardNode guard:
                    this.CheckNoJumpOutOfFinally(guard.ElseBlock, inLoop, inSwitch);
                    break;
                case TryCatchNode tryCatch:
                    this.CheckNoJumpOutOfFinally(tryCatch.TryBlock, inLoop, inSwitch);
                    this.CheckNoJumpOutOfFinally(tryCatch.CatchBlock ?? [], inLoop, inSwitch);
                    break;
            }
        }
    }

    /// <summary>
    /// Checks a function definition for type correctness.
    /// </summary>
    /// <remarks>
    /// An array of <c>NAUGHT</c> or a pointer to <c>NAUGHT</c> is rejected for a parameter and for a return type,
    /// mirroring the equivalent rejection for a variable declaration.
    /// </remarks>
    /// <param name="node">The function definition node to check.</param>
    private void CheckFunctionDefinition(FunctionDefinitionNode node)
    {
        this.PushScope();
        this.functionReturnTypeStack.Push(ResolveReturnType(node.ReturnTypeAnnotation));

        if (node.ReturnTypeAnnotation is PointerTypeAnnotation { Pointee: ScalarTypeAnnotation { Kind: LiteralType.Null } })
        {
            this.Error(
                $"A {Keywords.TypeNames.GalleryPictureOf} {Keywords.TypeNames.Naught} is not a valid return type for '{node.Name}'.  A concrete pointee type must be specified.",
                node.Span);
        }

        if (node.ReturnTypeAnnotation is ArrayTypeAnnotation { Element: ScalarTypeAnnotation { Kind: LiteralType.Null } })
        {
            this.Error(
                $"A LITTLE LIST OF NAUGHT is not a valid return type for '{node.Name}'.  A concrete element type must be specified.",
                node.Span);
        }

        foreach (TypedParameter parameter in node.Parameters)
        {
            this.DeclareSymbol(parameter.Name, TypeResolver.Resolve(parameter.TypeAnnotation));

            if (parameter.TypeAnnotation is PointerTypeAnnotation { Pointee: ScalarTypeAnnotation { Kind: LiteralType.Null } })
            {
                this.Error(
                    $"A {Keywords.TypeNames.GalleryPictureOf} {Keywords.TypeNames.Naught} is not a valid pointer type for parameter '{parameter.Name}'.  A concrete pointee type must be specified.",
                    parameter.Span);
            }
            else if (parameter.TypeAnnotation is ArrayTypeAnnotation { Element: ScalarTypeAnnotation { Kind: LiteralType.Null } })
            {
                this.Error(
                    $"A LITTLE LIST OF NAUGHT is not a valid array type for parameter '{parameter.Name}'.  A concrete element type must be specified.",
                    parameter.Span);
            }
        }

        this.CheckStatements(node.Body);
        this.functionReturnTypeStack.Pop();
        this.PopScope();
    }

    /// <summary>
    /// Resolves the written return type of a function.
    /// </summary>
    /// <param name="annotation">The written return type, or <c>null</c> for a function without one.</param>
    /// <returns>The return type, which is <see cref="VoidType"/> for a function without one.</returns>
    private static TopsyTurvyType ResolveReturnType(TypeAnnotation? annotation) =>
        annotation is null
            ? new VoidType()
            : TypeResolver.Resolve(annotation);

    /// <summary>
    /// Evaluates the type of an expression.
    /// </summary>
    /// <param name="expression">The expression to evaluate.</param>
    /// <returns>
    /// The type of the expression, <see cref="VoidType"/> for a call to a void function, or <see cref="ErrorType"/>
    /// when the type cannot be determined.
    /// </returns>
    private TopsyTurvyType EvaluateExpression(Expression expression)
    {
        TopsyTurvyType result = expression switch
        {
            PrefixExpressionNode prefix => this.InferPrefixExpression(prefix),
            LiteralNode literal => InferLiteralNode(literal),
            IdentifierNode identifier => this.InferIdentifier(identifier),
            TernaryExpressionNode ternary => this.InferTernary(ternary),
            ExpressionCastNode cast => TypeResolver.Resolve(cast.TypeAnnotation),
            ArrayIndexNode arrayIndex => this.InferArrayIndex(arrayIndex),
            ArrayLengthNode arrayLength => this.InferArrayLength(arrayLength),
            AddressOfExpressionNode addressOf => this.InferAddressOf(addressOf),
            DereferenceExpressionNode dereference => this.InferDereference(dereference),
            _ => new ErrorType()
        };

        if (result is not (ErrorType or VoidType))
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
    private static TopsyTurvyType InferLiteralNode(LiteralNode node) =>
        node.Type == LiteralType.Null
            ? new NullType()
            : new ScalarType(node.Type);

    /// <summary>
    /// Infers the type of an identifier node.
    /// </summary>
    /// <param name="node">The identifier node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferIdentifier(IdentifierNode node)
    {
        TopsyTurvyType? type = this.LookupSymbol(node.Name);
        if (type is null)
        {
            this.Error($"'{node.Name}' is not declared.", node.Span);
            return new ErrorType();
        }

        return type;
    }

    /// <summary>
    /// Infers the type of a prefix expression node according to its operator.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferPrefixExpression(PrefixExpressionNode node) => node.Operator switch
    {
        Operator.Summon => this.InferSummon(node),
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
        Operator.WovenOf => new ScalarType(LiteralType.String),
        _ => new ErrorType()
    };

    /// <summary>
    /// Infers the type of a boolean operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferBooleanOperator(PrefixExpressionNode node)
    {
        foreach (Expression argument in node.Arguments)
        {
            this.CheckCondition(argument, $"{node.Operator} operand");
        }

        return new ScalarType(LiteralType.Boolean);
    }

    /// <summary>
    /// Infers the type of an arithmetic operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferArithmeticOperator(PrefixExpressionNode node)
    {
        bool isAdditive = node.Operator is Operator.Sum or Operator.Difference;

        List<(Expression Expression, TopsyTurvyType Type)> operands = [];
        for (int i = 0; i < node.Arguments.Count; i++)
        {
            Expression argument = node.Arguments[i];
            TopsyTurvyType argumentType = this.EvaluateExpression(argument);
            if (argumentType is VoidType)
            {
                this.Error($"{node.Operator} operand must be numeric, got void.", argument.Span);
                return new ErrorType();
            }

            if (argumentType is ErrorType)
            {
                continue;
            }

            if (isAdditive && i == 0 && argumentType is PointerType pointer)
            {
                return this.InferPointerArithmetic(node, pointer);
            }

            if (!TypeRules.IsNumeric(argumentType))
            {
                this.Error($"{node.Operator} operand must be numeric, got {KeywordName(argumentType)}.", argument.Span);
                return new ErrorType();
            }

            operands.Add((argument, argumentType));
        }

        return CombineNumericTypes(operands);
    }

    /// <summary>
    /// Infers the type of a <c>SUM OF</c> or <c>DIFFERENCE OF</c> whose first operand is a pointer.
    /// </summary>
    /// <remarks>
    /// The first operand has already been evaluated by the caller.  Whether the pointer actually supports
    /// arithmetic, meaning it targets an array or YARN element rather than a single variable, is a property of its
    /// runtime target rather than of its declared type, so it cannot be checked here; it is enforced instead at the
    /// point of the arithmetic operation by the runtime pointer target.
    /// </remarks>
    /// <param name="node">The arithmetic expression node.</param>
    /// <param name="pointer">The type of the first operand.</param>
    /// <returns>The type of the first operand.</returns>
    private TopsyTurvyType InferPointerArithmetic(PrefixExpressionNode node, PointerType pointer)
    {
        if (node.Arguments.Count < 2)
        {
            this.Error($"{node.Operator} on a pointer requires an offset operand.", node.Span);
            return pointer;
        }

        TopsyTurvyType offsetType = this.EvaluateExpression(node.Arguments[1]);
        if (offsetType is VoidType)
        {
            this.Error($"{node.Operator} on a pointer requires an integer offset, got void.", node.Arguments[1].Span);
        }
        else if (offsetType is not ErrorType && !TypeRules.IsInteger(offsetType))
        {
            this.Error(
                $"{node.Operator} on a pointer requires an integer offset, got {KeywordName(offsetType)}.",
                node.Arguments[1].Span);
        }

        return pointer;
    }

    /// <summary>
    /// Infers the type of an equality operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferEqualityOperator(PrefixExpressionNode node)
    {
        ScalarType decree = new(LiteralType.Boolean);
        if (node.Arguments.Count < 2)
        {
            return decree;
        }

        TopsyTurvyType leftType = this.EvaluateExpression(node.Arguments[0]);
        TopsyTurvyType rightType = this.EvaluateExpression(node.Arguments[1]);
        if (leftType is VoidType || rightType is VoidType)
        {
            this.Error($"{node.Operator} cannot compare a void value.", node.Span);
        }
        else if (!TypeRules.AreComparable(leftType, rightType))
        {
            this.Error($"{node.Operator} cannot compare {KeywordName(leftType)} and {KeywordName(rightType)}.", node.Span);
        }

        return decree;
    }

    /// <summary>
    /// Infers the type of a comparison operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferComparisonOperator(PrefixExpressionNode node)
    {
        foreach (Expression argument in node.Arguments)
        {
            TopsyTurvyType argumentType = this.EvaluateExpression(argument);
            if (argumentType is VoidType)
            {
                this.Error($"{node.Operator} operand must be numeric, got void.", argument.Span);
            }
            else if (argumentType is not ErrorType && !TypeRules.IsNumeric(argumentType))
            {
                this.Error($"{node.Operator} operand must be numeric, got {KeywordName(argumentType)}.", argument.Span);
            }
        }

        return new ScalarType(LiteralType.Boolean);
    }

    /// <summary>
    /// Infers the type of a bitwise operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferBitwiseOperator(PrefixExpressionNode node)
    {
        List<(Expression Expression, TopsyTurvyType Type)> operands = [];
        foreach (Expression argument in node.Arguments)
        {
            TopsyTurvyType argumentType = this.EvaluateExpression(argument);
            if (argumentType is VoidType)
            {
                this.Error($"{node.Operator} requires integer operands, got void.", argument.Span);
                return new ErrorType();
            }

            if (argumentType is ErrorType)
            {
                continue;
            }

            if (!TypeRules.IsInteger(argumentType))
            {
                this.Error($"{node.Operator} requires integer operands, got {KeywordName(argumentType)}.", argument.Span);
                return new ErrorType();
            }

            operands.Add((argument, argumentType));
        }

        return CombineNumericTypes(operands);
    }

    /// <summary>
    /// Infers the type of a <see cref="Operator.TranspositionUp"/> or <see cref="Operator.TranspositionDown"/>
    /// prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferTranspositionOperator(PrefixExpressionNode node)
    {
        TopsyTurvyType valueType = this.EvaluateExpression(node.Arguments[0]);
        if (valueType is VoidType)
        {
            this.Error($"{node.Operator} requires integer operands, got void.", node.Arguments[0].Span);
            return new ErrorType();
        }

        if (valueType is not ErrorType && !TypeRules.IsInteger(valueType))
        {
            this.Error($"{node.Operator} requires integer operands, got {KeywordName(valueType)}.", node.Arguments[0].Span);
            return new ErrorType();
        }

        if (node.Arguments.Count > 1)
        {
            TopsyTurvyType shiftType = this.EvaluateExpression(node.Arguments[1]);
            if (shiftType is VoidType)
            {
                this.Error($"{node.Operator} BY clause requires an integer operand, got void.", node.Arguments[1].Span);
            }
            else if (shiftType is not ErrorType && !TypeRules.IsInteger(shiftType))
            {
                this.Error(
                    $"{node.Operator} BY clause requires an integer operand, got {KeywordName(shiftType)}.",
                    node.Arguments[1].Span);
            }
        }

        return valueType;
    }

    /// <summary>
    /// Infers the type of a summon operator prefix expression node.
    /// </summary>
    /// <param name="node">The prefix expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferSummon(PrefixExpressionNode node)
    {
        if (node.Arguments.Count == 0 || node.Arguments[0] is not IdentifierNode functionIdentifier)
        {
            return new ErrorType();
        }

        IReadOnlyList<FunctionSignature>? overloads = this.ResolveFunctionOverloads(functionIdentifier.Name, node.Span);
        if (overloads is null)
        {
            return new ErrorType();
        }

        IReadOnlyList<Expression> callArguments = [.. node.Arguments.Skip(1)];
        if (!overloads.Any(signature => signature.ParameterTypes.Count == callArguments.Count))
        {
            string arities = string.Join(" or ", overloads.Select(static signature => signature.ParameterTypes.Count).Distinct().OrderBy(static count => count));
            this.Error(
                $"Function '{functionIdentifier.Name}' expects {arities} argument(s), got {callArguments.Count}.",
                node.Span);

            return new ErrorType();
        }

        List<OverloadArgument> arguments = [];
        bool anyArgumentVoid = false;
        for (int i = 0; i < callArguments.Count; i++)
        {
            TopsyTurvyType argumentType = this.EvaluateExpression(callArguments[i]);
            if (argumentType is VoidType)
            {
                this.Error($"Argument {i + 1} of '{functionIdentifier.Name}' cannot be void.", callArguments[i].Span);
                anyArgumentVoid = true;
            }

            arguments.Add(new(argumentType, NumericLiteralValue(callArguments[i])));
        }

        if (anyArgumentVoid)
        {
            return new ErrorType();
        }

        OverloadResolution<FunctionSignature> resolution = OverloadResolver.Resolve(
            overloads,
            static signature => signature.ParameterTypes,
            arguments);

        if (resolution.Outcome == OverloadOutcome.Ambiguous)
        {
            this.Error(
                $"Call to function '{functionIdentifier.Name}' is ambiguous between {resolution.ArityMatches.Count} overloads.",
                node.Span);
        }
        else if (resolution.Match is null)
        {
            this.ReportNoMatchingOverload(functionIdentifier.Name, resolution.ArityMatches, arguments, callArguments, node.Span);
        }

        return resolution.Match?.ReturnType ?? new ErrorType();
    }

    /// <summary>
    /// Reports a diagnostic for a call that matched no overload by argument type, after arity had already narrowed
    /// the overload set to at least one candidate.
    /// </summary>
    /// <remarks>
    /// With exactly one arity-matching candidate, a diagnostic is reported against each argument it rejects, naming
    /// the single expected type.  With more than one, naming a single expected type per argument would be
    /// misleading, so a single overload-level diagnostic is reported instead.
    /// </remarks>
    /// <param name="functionName">The called function name, for the diagnostic message.</param>
    /// <param name="arityMatches">The overloads that matched the call argument count.</param>
    /// <param name="arguments">The type and any literal value of each call argument, in order.</param>
    /// <param name="callArguments">The call argument expressions, in order.</param>
    /// <param name="span">The call source span, used when there is more than one arity-matching overload.</param>
    private void ReportNoMatchingOverload(
        string functionName,
        IReadOnlyList<FunctionSignature> arityMatches,
        IReadOnlyList<OverloadArgument> arguments,
        IReadOnlyList<Expression> callArguments,
        SourceSpan span)
    {
        if (arityMatches.Count != 1)
        {
            this.Error($"No overload of function '{functionName}' matches the given argument types.", span);
            return;
        }

        FunctionSignature signature = arityMatches[0];
        for (int i = 0; i < signature.ParameterTypes.Count; i++)
        {
            if (!this.CheckAssignable(signature.ParameterTypes[i], callArguments[i], arguments[i].Type))
            {
                (string expected, string actual) = MismatchNames(signature.ParameterTypes[i], arguments[i].Type);
                this.Error($"Argument {i + 1} of '{functionName}' expects {expected}, got {actual}.", callArguments[i].Span);
            }
        }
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
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferTernary(TernaryExpressionNode node)
    {
        this.CheckCondition(node.Condition, "Ternary condition");

        TopsyTurvyType trueType = this.EvaluateExpression(node.TrueValue);
        TopsyTurvyType falseType = this.EvaluateExpression(node.FalseValue);
        if (trueType is VoidType || falseType is VoidType)
        {
            this.Error("Ternary arm cannot be void.", node.Span);
            return new ErrorType();
        }

        if (trueType is ErrorType)
        {
            return falseType;
        }

        if (falseType is ErrorType)
        {
            return trueType;
        }

        bool sameShapeButDifferentContents =
            (trueType, falseType) is (ArrayType, ArrayType) or (PointerType, PointerType)
            && !TypeRules.Matches(trueType, falseType);

        if (!TypeRules.AreComparable(trueType, falseType) || sameShapeButDifferentContents)
        {
            (string first, string second) = MismatchNames(trueType, falseType);
            this.Error($"Ternary arms have incompatible types: {first} and {second}.", node.Span);
            return new ErrorType();
        }

        if (TypeRules.IsNumeric(trueType) && TypeRules.IsNumeric(falseType))
        {
            return CombineNumericTypes([(node.TrueValue, trueType), (node.FalseValue, falseType)]);
        }

        // An arm whose element or pointee type is unknown must not hide the other arm's element or pointer type.
        return trueType is ArrayType { Element: ErrorType } or PointerType { Pointee: ErrorType }
            ? falseType
            : trueType;
    }

    /// <summary>
    /// Infers the type of an array length expression node and checks that its operand is an array or a string.
    /// </summary>
    /// <param name="node">The array length expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferArrayLength(ArrayLengthNode node)
    {
        TopsyTurvyType? targetType = this.LookupSymbol(node.ArrayName);
        if (targetType is null)
        {
            this.Error($"'{node.ArrayName}' is not declared.", node.Span);
            return new ErrorType();
        }

        if (targetType is not (ArrayType or ScalarType { Kind: LiteralType.String }))
        {
            this.Error($"RECKONING OF requires an array or a YARN, got {KeywordName(targetType)}.", node.Span);
        }

        return new ScalarType(LiteralType.Integer);
    }

    /// <summary>
    /// Infers the type of an array index expression node based on the index type and the array element type.
    /// </summary>
    /// <param name="node">The array index expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferArrayIndex(ArrayIndexNode node)
    {
        TopsyTurvyType indexType = this.EvaluateExpression(node.Index);
        if (indexType is VoidType)
        {
            this.Error("Array index must be an integer type, got void.", node.Index.Span);
        }
        else if (indexType is not ErrorType && !TypeRules.IsInteger(indexType))
        {
            this.Error($"Array index must be an integer type, got {KeywordName(indexType)}.", node.Index.Span);
        }

        return this.LookupSymbol(node.ArrayName) switch
        {
            ScalarType { Kind: LiteralType.String } => new ScalarType(LiteralType.Char),
            ArrayType array => array.Element,
            _ => new ErrorType()
        };
    }

    /// <summary>
    /// Infers the type of an address-of expression node.
    /// </summary>
    /// <remarks>
    /// Checks only that the target variable is declared.  Whether the pointee type suits the surrounding
    /// declaration, assignment or argument is checked there.
    /// </remarks>
    /// <param name="node">The address-of expression node to infer the type of.</param>
    /// <returns>The pointer type, or <see cref="ErrorType"/> if the target variable is not declared.</returns>
    private TopsyTurvyType InferAddressOf(AddressOfExpressionNode node)
    {
        TopsyTurvyType? targetType = this.LookupSymbol(node.VariableName);
        if (targetType is null)
        {
            this.Error($"'{node.VariableName}' is not declared.", node.Span);
            return new ErrorType();
        }

        return new PointerType(TypeRules.GetPointeeTypeForTarget(targetType));
    }

    /// <summary>
    /// Infers the type of a pointer dereference expression node.
    /// </summary>
    /// <param name="node">The dereference expression node to infer the type of.</param>
    /// <returns>The type of the expression.</returns>
    private TopsyTurvyType InferDereference(DereferenceExpressionNode node)
    {
        TopsyTurvyType? declaredType = this.LookupSymbol(node.PointerName);
        if (declaredType is null)
        {
            this.Error($"'{node.PointerName}' is not declared.", node.Span);
            return new ErrorType();
        }

        if (declaredType is not PointerType pointer)
        {
            this.Error($"'{node.PointerName}' is not a pointer.", node.Span);
            return new ErrorType();
        }

        return pointer.Pointee;
    }

    /// <summary>
    /// Pushes a new scope frame onto the scope stack.
    /// </summary>
    /// <remarks>
    /// Creates a new variable/parameter scope for the current block of code.
    /// </remarks>
    private void PushScope() => this.scopeStack.Push(new(StringComparer.Ordinal));

    /// <summary>
    /// Pops the current scope frame from the scope stack.
    /// </summary>
    private void PopScope() => this.scopeStack.Pop();

    /// <summary>
    /// Declares a symbol in the current scope frame.
    /// </summary>
    /// <param name="name">The name of the symbol.</param>
    /// <param name="type">The type of the symbol.</param>
    private void DeclareSymbol(string name, TopsyTurvyType type)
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
    private TopsyTurvyType? LookupSymbol(string name)
    {
        foreach (Dictionary<string, TopsyTurvyType> scope in this.scopeStack)
        {
            if (scope.TryGetValue(name, out TopsyTurvyType? type))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>
    /// Checks that a value can be given to a target of a declared type, reporting a literal which is out of range.
    /// </summary>
    /// <remarks>
    /// A numeric literal takes the type of its target when its value fits, even where that narrows it.  A literal
    /// which does not fit is reported here, and then treated as accepted so that no second diagnostic follows.
    /// </remarks>
    /// <param name="targetType">The declared type of the target.</param>
    /// <param name="value">The value expression.</param>
    /// <param name="valueType">The type of the value expression.</param>
    /// <returns><c>false</c> if the types do not match and the caller must report it, otherwise <c>true</c>.</returns>
    private bool CheckAssignable(TopsyTurvyType targetType, Expression value, TopsyTurvyType valueType)
    {
        object? literal = NumericLiteralValue(value);
        switch (TypeRules.CheckNumericLiteral(literal, targetType))
        {
            case NumericLiteralFit.Fits:
                return true;
            case NumericLiteralFit.OutOfRange:
                this.ReportOutOfRange(literal, targetType, value.Span);
                return true;
            default:
                return TypeRules.IsAssignableFrom(targetType, valueType);
        }
    }

    /// <summary>
    /// Checks a <c>WHEN ACTING AS</c> literal against the type of the switch expression.
    /// </summary>
    /// <param name="switchType">The type of the switch expression.</param>
    /// <param name="literal">The case literal.</param>
    /// <param name="span">The span to report errors against.</param>
    private void CheckCaseLiteral(TopsyTurvyType switchType, object literal, SourceSpan span)
    {
        NumericLiteralFit fit = TypeRules.CheckNumericLiteral(literal, switchType);
        if (fit == NumericLiteralFit.OutOfRange)
        {
            this.ReportOutOfRange(literal, switchType, span);
            return;
        }

        LiteralType? caseKind = InferLiteralValueType(literal);
        if (fit == NumericLiteralFit.Fits || caseKind is null)
        {
            return;
        }

        TopsyTurvyType caseType = caseKind.Value == LiteralType.Null
            ? new NullType()
            : new ScalarType(caseKind.Value);
        if (!TypeRules.IsAssignableFrom(switchType, caseType))
        {
            this.Error(
                $"WHEN ACTING AS case type {KeywordName(caseType)} does not match IN WHICH CAPACITY? expression type {KeywordName(switchType)}.",
                span);
        }
    }

    /// <summary>
    /// Checks that an expression used as a condition or boolean operand is a <c>DECREE</c>.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="subject">What the expression is, as named at the start of the diagnostic.</param>
    private void CheckCondition(Expression expression, string subject)
    {
        TopsyTurvyType type = this.EvaluateExpression(expression);
        if (type is VoidType)
        {
            this.Error($"{subject} must be DECREE, got void.", expression.Span);
        }
        else if (type is not (ErrorType or ScalarType { Kind: LiteralType.Boolean }))
        {
            this.Error($"{subject} must be DECREE, got {KeywordName(type)}.", expression.Span);
        }
    }

    /// <summary>
    /// Gets the type resulting from combining numeric operands.
    /// </summary>
    /// <remarks>
    /// Where one of two operands is a literal, it first takes the type of the other if its value fits.  The result
    /// is then the wider of the operand types.
    /// </remarks>
    /// <param name="operands">The operands which were typed successfully, each with its numeric type.</param>
    /// <returns>The resulting type, or <see cref="ErrorType"/> if there are no operands.</returns>
    private static TopsyTurvyType CombineNumericTypes(IReadOnlyList<(Expression Expression, TopsyTurvyType Type)> operands)
    {
        if (operands.Count == 0)
        {
            return new ErrorType();
        }

        if (operands.Count == 1)
        {
            return operands[0].Type;
        }

        (Expression first, TopsyTurvyType firstType) = operands[0];
        (Expression second, TopsyTurvyType secondType) = operands[1];
        object? firstLiteral = NumericLiteralValue(first);
        object? secondLiteral = NumericLiteralValue(second);

        if (firstLiteral is not null && secondLiteral is null)
        {
            firstType = TypeRules.GetLiteralOperandType(firstLiteral, firstType, secondType);
        }
        else if (secondLiteral is not null && firstLiteral is null)
        {
            secondType = TypeRules.GetLiteralOperandType(secondLiteral, secondType, firstType);
        }

        return TypeRules.WiderOf(firstType, secondType);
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
    /// Gets the value of an expression which is written as a numeric literal.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The literal value, or <c>null</c> if the expression is not a numeric literal.</returns>
    private static object? NumericLiteralValue(Expression expression) =>
        expression is LiteralNode { Value: int or long or double } literal
            ? literal.Value
            : null;

    /// <summary>
    /// Reports a numeric literal whose value lies outside the range of its target type.
    /// </summary>
    /// <param name="literal">The literal value.</param>
    /// <param name="targetType">The type which cannot hold it.</param>
    /// <param name="span">The span to report the error against.</param>
    private void ReportOutOfRange(object? literal, TopsyTurvyType targetType, SourceSpan span) =>
        this.Error(
            string.Create(CultureInfo.InvariantCulture, $"{literal} is out of range for {targetType.DisplayName}."),
            span);

    /// <summary>
    /// Gets the names of two types which do not match, for a diagnostic.
    /// </summary>
    /// <remarks>
    /// Element and pointee types are named only when both types are arrays or both are pointers, as only then is
    /// that where they differ.
    /// </remarks>
    /// <param name="expected">The first type.</param>
    /// <param name="actual">The second type.</param>
    /// <returns>The two names.</returns>
    private static (string Expected, string Actual) MismatchNames(TopsyTurvyType expected, TopsyTurvyType actual) =>
        (expected, actual) is (ArrayType, ArrayType) or (PointerType, PointerType)
            ? (expected.DisplayName, actual.DisplayName)
            : (KeywordName(expected), KeywordName(actual));

    /// <summary>
    /// Gets the keyword naming a type, leaving out any element or pointee type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The Topsy Turvy keyword for the type.</returns>
    private static string KeywordName(TopsyTurvyType type) => type switch
    {
        ArrayType => Keywords.TypeNames.LittleListOf,
        PointerType => Keywords.TypeNames.GalleryPictureOf,
        _ => type.DisplayName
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
