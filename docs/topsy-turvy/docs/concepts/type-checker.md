---
sidebar_position: 5
---

# Type Checker

The Type Checker analyses a parsed Topsy Turvy programme and verifies that all types are used consistently before the programme is executed.  It sits between the [Parser](./parser.md) and the [Runtime](./runtime.md) in the execution pipeline: a successful parse that produces a valid AST is a necessary precondition, and the runtime only receives the programme if the type check also succeeds.

## Implementation

The Type Checker is implemented in the `BWHazel.TopsyTurvy.TypeChecker` namespace.  Its public entry point is the `TopsyTurvyTypeChecker` class, which exposes a single `Check(ProgramNode, sourceFileResolver, externalFunctions)` method and returns a `TypeCheckResult`.  The optional `sourceFileResolver` delegate resolves a `PRAY ADMIT` import filename to its source text so that functions declared in imported files are visible to the check.  Passing `null` leaves imported functions unresolved.  The optional `externalFunctions` parameter is a `BindingCatalogue`, defaulting to `BindingCatalogue.Default`, that supplies the signatures of Standard Library and admitted external functions so that a `SUMMON` call to one of them also type-checks.  Please see [Function Binding](./function-binding.md) for how this catalogue is built.

### Type Check Result

`TypeCheckResult` is a record containing two members:

* **`Model`:** A `SemanticModel` mapping of the type information derived during the check (please see below).
* **`Diagnostics`:** An `IReadOnlyList<Diagnostic>` of all issues discovered during the check.  Each `Diagnostic` carries a `DiagnosticSeverity` of either `Error` or `Warning`.

The `Success` property returns `true` only when no error severity diagnostic was produced.  Warnings do not prevent execution whereas errors do.

### Semantic Model

The `SemanticModel` stores the inferred type information for the programme so that it can be queried after the check completes.  It exposes three query methods:

|Method|Description|
|-|-|
|`GetExpressionType(Expression)`|Returns the inferred `LiteralType?` for a given AST expression node, or `null` if the type could not be determined.|
|`GetSymbolType(string)`|Returns the declared `LiteralType?` for a named variable or parameter in the current scope.|
|`GetFunctionSignature(string)`|Returns the `FunctionSignature` for a named function, or `null` if not found.|

The model uses object identity (reference equality) rather than value equality when keying on expression nodes so that structurally-identical nodes in different positions of the tree are tracked separately.

### Function Signature

The `FunctionSignature` is a record that captures the type information needed to type-check a function call.  `ReturnType` is `null` for void functions, those declared without `TO FIND`.

## Two-Pass Architecture

The type check proceeds in two sequential passes over the AST, both driven by the internal `TypeCheckVisitor` class.

### Pass 1: Function Signature Collection

The first pass scans every `FunctionDefinitionNode` in the programme, including those nested inside loops, conditionals and other functions, and records a `FunctionSignature` in the `SemanticModel` for each one.

This pass exists solely to support **forward references** where a call to a function that is declared later in the source must still resolve correctly during pass 2.  Without a dedicated first pass the order in which functions appear in the source would determine whether calls to them type-check.

When the current file declares a namespace with `TOWN`, every signature collected from it is recorded under a namespace-qualified key rather than its bare name.  The same qualification applies when collecting signatures contributed by a `PRAY ADMIT`-imported file: its own namespace, if it declares one, is used, not the importing file.

Imported files are not read by the type checker itself.  It hands the `sourceFileResolver` delegate to `ImportLoader` in the [Parser](./parser.md), which loads and parses every imported file, including those imported by imported files, and returns them with each file placed after its own imports.  The type checker then collects signatures from each returned file in turn, followed by the entry file.  An import that cannot be resolved or parsed is skipped here without a diagnostic, since it surfaces as a proper error when the programme runs.

Once every Topsy Turvy function signature has been collected, a further step records a signature for each function in the `externalFunctions` catalogue that has not already been claimed by a Topsy Turvy function of the same qualified name and parameter types.  This means a Topsy Turvy function always takes priority over a Standard Library or admitted external function of the same signature: the external one is simply skipped.  This shadowing rule is enforced independently by several parts of the toolchain and is described fully on the [Function Binding](./function-binding.md) page.

### Pass 2: Statement and Expression Type Checking

The second pass walks every node in the programme carrying the scope stacks below, plus two tables that record inner types for expressions:

|Stack|Contents|Lifetime|
|-|-|-|
|Scope|Maps of variable and parameter name to the declared `LiteralType`, one frame per block.|Pushed on block entry and popped on block exit.|
|Array Element Type|Maps of array variable name to element `LiteralType`, mirrors the Scope Stack frame structure.  The literal type for an array is `Array` with no type information, which this stack stores.|Same lifetime as Scope Stack.|
|Pointer Pointee Type|Maps of pointer variable name to declared pointee `LiteralType`, mirrors the Array Element Type stack in the same way and for the same reason: the literal type for a pointer is `Pointer` with no type information of its own.|Same lifetime as Scope Stack.|
|Function Return Type|The declared return type `LiteralType?` of the enclosing function or `null` for void.|Pushed on function entry and popped on exit.|
|Function Return Element Type|The declared array element type `LiteralType?` of the enclosing function, `null` when the function does not return an array.|Pushed on function entry and popped on exit.|
|Function Return Pointee Type|The declared pointer pointee type `LiteralType?` of the enclosing function, `null` when the function does not return a pointer.|Pushed on function entry and popped on exit.|

The scope stacks cover variables and parameters.  An expression that is not a plain variable, such as a `SUMMON` of a function returning an array, a pointer produced by `GALLERY PICTURE TO` or pointer arithmetic, or a ternary of arrays or pointers, has its inner type recorded in one of two tables keyed by node identity, `expressionElementTypes` and `expressionPointeeTypes`.  They exist because the inferred type of an expression is a bare `LiteralType`, which cannot carry an element or pointee type.  An inner type is absent only after an error has already been reported for the expression, in which case the comparison is skipped so one mistake does not produce a second, misleading diagnostic.

Each expression node in the AST is visited to infer its type and the result is recorded in the `SemanticModel`.  Statement nodes are checked against the inferred types of their constituent expressions.  Examples include:

* **Assignment:** The right-hand side type must be compatible with the variable declared type.
* **Function call:** Argument count and types must match the callee `FunctionSignature`, whether the callee is a Topsy Turvy function or one recorded from the `externalFunctions` catalogue.  A bare function name is resolved to a signature by trying, in order:
    * The caller namespace.
    * Each namespace opened with `PRAY RECOGNISE`.
    * Then the global, non-namespaced, table.
    * Matching more than one open namespace is itself an error, requiring a fully-qualified name to disambiguate.
* **`SHOULD IT TRANSPIRE THAT` / `WHILST` conditions:** The condition expression must be `DECREE`.
* **`AND SO I FIND`:** The expression type must match the enclosing function return type.  Using it in a void function is an error.
* **`A HIDEOUS CURSE ON`:** The payload must be `YARN`.
* **`PRAY TELL`:** The target variable must be declared as `YARN`.
* **Array and Pointer Arguments, Returns and Assignments:** Wherever an array or pointer is passed to a parameter, returned by `AND SO I FIND` or assigned, it must match exactly:
    * An array must have the declared element type, and a pointer the declared pointee type.
    * No numeric widening applies to either.
    * Functions that differ only in an array element type or a pointer pointee type are distinct overloads, so each `FunctionSignature` records these types alongside the parameter types.
* **Array Element Assignment:** The assigned value must match the array declared element type.
* **`GALLERY PICTURE TO` (Address-Of):** The target must be an already-declared variable whose type, or whose element type for an array or `STITCH` for a `YARN`, exactly matches the pointer declared pointee type.  Unlike ordinary assignment, matching is exact: no numeric widening is permitted, since a pointer aliases real storage and a write through it must preserve that storage actual type.
* **`VIEW FROM ... IS APPOINTED` (Dereference Assignment):** The assigned value must be compatible with the pointer declared pointee type, following the normal widening hierarchy, since this is an ordinary write to existing storage rather than a re-point.

Type compatibility follows a **widening hierarchy** for numeric types.  Narrower integer and floating-point types are considered compatible with wider ones, e.g. `PEER` is compatible with `FATHOM`.  All other combinations are strict.

Expression casts (`AS IT WERE` ... `AS A`) are trusted at compile time: the type checker records the declared target type as the inferred type of the cast expression without verifying that the conversion is safe.  This is a deliberate design decision: cast safety is the programmer's responsibility and is enforced at runtime by the interpreter `CastTo()` method.

#### Overload Resolution

Once the tiered lookup above has found the functions sharing a name, the call is resolved among them in three steps:

1. Candidates whose parameter count differs from the argument count are discarded.
2. Each remaining candidate is scored by summing a cost for every argument:
    * An argument of exactly the parameter type costs nothing.
    * A numeric argument that widens to the parameter type costs the distance between the two along the widening order, so `PEER` to `FATHOM` costs more than `PEER` to `CHANCELLOR`.
    * An array or pointer argument costs nothing if its element or pointee type is identical to the parameter, and otherwise rejects the candidate, since these types never widen.
    * Any other argument the parameter cannot accept rejects the candidate.
    * An argument whose type could not be inferred is skipped, because an error has already been reported for it and a second, misleading overload diagnostic would only add noise.
3. The lowest score wins.  Two candidates tied on the lowest score make the call ambiguous and no surviving candidate is a no-matching-overload error.

The `Interpreter` repeats this scoring at runtime over the evaluated argument values, since the checker does not hand its chosen overload to the interpreter.  This is why `TopsyTurvyValue` arrays and pointers carry their element and pointee types.

## Integration with the Pipeline

The `TopsyTurvyTypeChecker` is invoked by the CLI `ProgramRunner` immediately after a successful parse.  If the `TypeCheckResult` is not successful, execution stops and the diagnostics are displayed to the user and the interpreter is never called.

The Language Server, specifically the `TextDocumentSyncHandler`, runs the same type check after every successful parse and merges the resulting diagnostics with any parse diagnostics before publishing them to the editor.
