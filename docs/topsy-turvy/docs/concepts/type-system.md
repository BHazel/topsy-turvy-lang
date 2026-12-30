---
sidebar_position: 5
---

# Type System

The type system defines how the _Operetta Toolchain_ represents types and the rules for how they relate, such as which values can be assigned to a variable and which overload a function call selects.

Types are checked at two stages, by the [Type Checker](./type-checker.md) before a programme runs and by the [Runtime](./runtime.md) during execution.  Both use the same definitions and rules, so their behaviour is consistent.

## Written and Resolved Types

A type appears in the toolchain in two forms:

* A **written type** is what the source code says.  The [Parser](./parser.md) records it in the [AST](./ast.md#type-annotations) as a `TypeAnnotation`, along with its position in the source.
* A **resolved type** is what it means.  This is a `TopsyTurvyType`, which everything after the parser works with.

The `TypeResolver` class turns the first into the second.

```mermaid
flowchart LR
    S["Source code<br/><em>LITTLE LIST OF PEER</em>"]
    W["<strong>ArrayTypeAnnotation</strong><br/>Element: <em>ScalarTypeAnnotation</em>"]
    R["<strong>ArrayType</strong><br/>Element: <em>ScalarType</em>"]
    S -->|Parser| W
    W -->|TypeResolver| R
```

The two are kept separate because a parser only knows what was written.  Every type currently in the language can be resolved from its written form alone.  This would not be true of user-defined types, such as structures, which the language does not yet support: a name in the source could only be resolved after finding the matching declaration.

## Implementation

The type system is implemented in the `BWHazel.TopsyTurvy.TypeSystem` project.  Written types are part of the AST, so they are in the `BWHazel.TopsyTurvy.Ast.Types` namespace.

### Types

A `TopsyTurvyType` is an abstract record with a `DisplayName`, used wherever a type is shown to a user.  The concrete types are:

|Type|Describes|Members|
|-|-|-|
|`ScalarType`|A single value, identified by a `LiteralType` kind.|`Kind`|
|`ArrayType`|An array.|`Element`|
|`PointerType`|A pointer.|`Pointee`|
|`NullType`|The type of `NAUGHT`.||
|`VoidType`|The absence of a return value.||
|`ErrorType`|A type which could not be determined.||

The last three are types of the toolchain rather than of Topsy Turvy, as they cannot be written in a programme.  `ErrorType` lets the checker carry on after a mistake without reporting further problems which are only caused by the first.

#### Types Within Types

The `Element` of an array and the `Pointee` of a pointer are types themselves.  A type is therefore a single value which describes itself completely:

```csharp
TopsyTurvyType arrayOfNumbers = new ArrayType(new ScalarType(LiteralType.Integer));
```

Code holding a type never needs to carry anything else alongside it.  This also means that a `TopsyTurvyType` can describe any depth of nesting, such as an array of arrays, although the parser does not currently accept nested types.

#### Equality

As records, types compare by their contents, so two arrays of `PEER` built separately are equal:

```csharp
bool isSame = new ArrayType(new ScalarType(LiteralType.Integer))
    == new ArrayType(new ScalarType(LiteralType.Integer));  // true
```

### Type Rules

The `TypeRules` class holds the rules for comparing and converting types.  Its main methods are:

|Method|Determines|
|-|-|
|`Matches()`|Whether two types are the same.  An `ErrorType` matches any type.|
|`IsAssignableFrom()`|Whether a value of one type can be stored where another is expected.|
|`AreComparable()`|Whether values of two types can be compared.|
|`WiderOf()`|The wider of two numeric types.|
|`WideningDistance()`|The distance between two numeric types in the widening order.|
|`CheckNumericLiteral()`|Whether a numeric literal fits within a type.|

The numeric types are held in a single ordered list, from widest to narrowest, which the widening methods are based on.  Which conversions the language allows is defined by the language specification.

### Overload Resolution

Several functions may share a name provided their parameters differ.  These are called overloads, and `OverloadResolver` decides which of them a call refers to:

1. **Count the arguments.**  Overloads with a different number of parameters are discarded.
2. **Check each argument against its parameter.**  One unsuitable argument discards the whole overload.

    |The argument|Result|
    |-|-|
    |Has the same type as the parameter.|Accepted at no cost.|
    |Can be widened to the parameter type, such as a `PEER` passed as a `CHANCELLOR`.|Accepted, adding the _widening distance_ between the two types.|
    |Is a number written in the call which fits a smaller parameter type, such as `5` passed as a `SAUSAGE-ROLL`.|Accepted, adding one to the _narrowing count_.|
    |Has an `ErrorType`, as a mistake has already been reported for it.|Ignored.|
    |Is anything else.|The overload is discarded.|

3. **Pick the best of those remaining.**  The overload with the lowest narrowing count wins.  If several share it, the one with the smallest total widening distance wins.

For example, given one overload taking a `CHANCELLOR` and another taking a `SAUSAGE-ROLL`, a call passing `5` selects the `CHANCELLOR`.  A written `5` is a `PEER`, so it only needs widening for the first overload but narrowing for the second.

The result is returned as an `OverloadResolution`, whose outcome is `Matched`, `Ambiguous` when two candidates tie, or `NoMatch`.  The resolver does not report anything itself: the caller decides what an unsuccessful outcome means, so the Type Checker raises a diagnostic and the interpreter raises a runtime error.

The resolver does not depend on how a function is represented.  The caller supplies the candidates and a way to get the parameter types of each, so the same code serves functions written in Topsy Turvy and those provided through [Function Binding](./function-binding.md).

## Where It Is Used

|Component|Use|
|-|-|
|[Type Checker](./type-checker.md)|Infers the type of every expression and checks it against the rules.|
|[Runtime](./runtime.md)|Gives every value its type and converts values to declared types.|
|[Function Binding](./function-binding.md)|Describes the parameters and return types of .NET functions.|
|[Analysis](./analysis.md)|Shows types in hover text and signature help.|
|Web Editor|Offers types in the visual editor.|
|UtopIR Transformer|Reads the types in the Topsy Turvy AST when lowering it to UtopIR.|

UtopIR, the intermediate representation used for compilation, currently has its own simpler types, so only the transformer which produces it uses this type system.
