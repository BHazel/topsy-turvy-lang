---
sidebar_position: 0
---

# Language Design

The _Operetta_ implementation of Topsy Turvy uses standard conventions in programming language design, split into stages:

* A formal language [**Grammar**](./grammar.md) and specification define the Topsy Turvy language.
* The source code is transformed by the [**Pre-Processor**](./pre-processor.md) to simplify or remove unnecessary components.
* The transformed code is then parsed through a [**Parser**](./parser.md), which is split into several layers, all underpinned by the Lexer, which identifies individual tokens.
* The result of the parser is an [**Abstract Syntax Tree (AST)**](./ast.md) which is a hierarchical tree-like representation of the source code.
* The types used throughout are described by the [**Type System**](./type-system.md), which the later stages all share.
* The AST is then checked by the [**Type Checker**](./type-checker.md), which verifies that all types are used consistently before execution begins.
* Standard Library and external functions undergo [**Function Binding**](./function-binding.md) so they are available to code during execution.
* The checked AST can then be run in a [**Runtime**](./runtime.md) environment, such as by the Interpreter, as an actual running programme.

Additionally, the AST can undergo [**Analysis**](./analysis.md) to provide useful information and rich experiences when working with code, exposed to editors and tools via a [**Language Server**](./language-server.md) or even regenerate valid Topsy Turvy source code.  A running programme can also be paused and inspected through the [**Debugger**](./debugger.md), which observes the Runtime rather than replacing it.

```mermaid
flowchart LR
    G["Grammar"]
    PP["Pre-Processor"]
    P["Parser"]
    AST["AST"]
    TS["Type System"]
    TC["Type Checker"]
    FB["Function Binding"]
    R["Runtime"]
    A["Analysis"]
    LS["Language Server"]
    D["Debugger"]

    G --> PP --> P --> AST
    AST --> TC --> FB --> R
    AST --> A --> LS
    R --> D
    TS -.-> TC
    TS -.-> R

    click G "./grammar"
    click PP "./pre-processor"
    click P "./parser"
    click AST "./ast"
    click TS "./type-system"
    click TC "./type-checker"
    click FB "./function-binding"
    click R "./runtime"
    click A "./analysis"
    click LS "./language-server"
    click D "./debugger"
```
