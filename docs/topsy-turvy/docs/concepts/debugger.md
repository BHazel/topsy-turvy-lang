---
sidebar_position: 8
---

# Debugger

The _Operetta Debugger_ allows a developer to pause a running Topsy Turvy programme, inspect its variables and call stack and step through it statement by statement.  It has two front ends that share a single engine:

* An interactive console in the CLI via the `director` command (alias `debug`).
* The Visual Studio Code extension which conforms to the [Debug Adapter Protocol](https://microsoft.github.io/debug-adapter-protocol/) (DAP).

```sh
operetta director path/to/programme.topsy
```

Both front ends drive the exact same underlying session.  Nothing about pausing, stepping or evaluating differs between them.

## Implementation

:::warning
**Imported Functions Not Supported**

Debugging inside functions imported using `PRAY ADMIT` is not yet supported.  The debugger runs them but never pauses in them.  A step into one behaves like a step over.

This is because `SourceSpan` carries a line and column but no file identity.  For example, a breakpoint on line 12 of the main file would also match line 12 of an imported file, pausing execution somewhere the developer never set a breakpoint.
:::

The implementation is split across three projects, in a similar fashion to the [Language Server](./language-server.md):

* **`BWHazel.TopsyTurvy.Debugger`:** The protocol-agnostic engine comprising the key classes of `DebugSession`, `DebuggerExecutionObserver` and the supporting frame, scope and breakpoint types.  The front-ends communicate with `DebugSession` and not the [Runtime](./runtime.md) directly.
* **`BWHazel.TopsyTurvy.DebuggerHost`:** The DAP shell, translating each DAP request into the matching `DebugSession` call and each `DebugSession` event into a DAP event.
* **`BWHazel.TopsyTurvy.Cli.Debug` folder:** The interactive debugger in the CLI, parsing typed commands and printing the session's state.

### The Observer

The [Interpreter](./runtime.md) has no built-in notion of breakpoints or stepping.  Instead it accepts an optional `IExecutionObserver` and calls it at four points:

* Before executing a statement.
* On entering a function.
* On exiting a function.
* When an exception is unhandled.

When no observer is supplied (every non-debugging invocation of the interpreter) these calls perform no action so the debugger adds no overhead or behavioural change to ordinary execution.

`DebuggerExecutionObserver` is the debugger's implementation of this interface.  Each time the interpreter is about to run a statement, it asks the observer whether to carry on.  The observer answers by checking, in order, whether the user asked for a manual pause, whether a breakpoint is set on the statement's line, and whether the current step has finished.  If any is true, the observer holds the interpreter on that statement until the user resumes, as described below.  The function enter and exit calls let the observer keep its own record of the call stack.

The observer must be told about each unhandled error only once.  A runtime error is thrown as a .NET exception, which passes back through every statement that was running when it occurred, such as the enclosing loop and function body.  Each of those would report it again.  To prevent this, the interpreter tags the exception the first time it reports it.  Every .NET exception has a `Data` dictionary for attaching extra information, and the interpreter adds a marker entry there.  Statements further out see the marker and therefore ignore it.

### Pausing and Resuming

Pausing is implemented as a real block: when a pause condition is met, the interpreter's thread waits on a `SemaphoreSlim` inside `OnBeforeStatement` until the  front-end releases it.  This is why inspecting variables while paused sees a perfectly consistent snapshot: the interpreter is not running while paused as it is synchronously blocked.

Preparing a resume (`Continue`, `StepOver`, `StepIn`, `StepOut`) and releasing the semaphore are deliberately two separate steps.  A session starts paused before any statement has run, so that breakpoints can be set first, and the interpreter does not start until the first resume call.  At that moment nothing has blocked on the semaphore yet.

A semaphore holds a count of permits, where each permit lets one waiting thread through.  Releasing it with no thread waiting leaves an unused permit behind.  The **next** time the interpreter pauses, it finds that permit already available and carries straight on, so the pause is skipped.  The prepare/release split avoids this by only releasing when a thread is known to be blocked.

### The Call Stack

The observer keeps its own list of active calls rather than inspecting the interpreter's C# call stack.  `OnFunctionEnter` adds an entry to the list and `OnFunctionExit` removes it.  The list starts with one entry for the top-level programme, so there is always at least one.

Two types describe an entry, one for each side of the pause:

* **`DebugFrameState`:** The observer's private, mutable record of one active call.  `OnBeforeStatement` updates it with the statement about to run and the environment in effect, so it always reflects where that call has got to.
* **`StackFrame`:** An immutable copy of that record, handed to the front ends.  A front end never holds a live `DebugFrameState`, so it cannot see execution moving underneath it.

`DebugSession.GetCallStack()` is only valid while paused.  It asks the observer for a snapshot, which copies each `DebugFrameState` into a `StackFrame` and returns the newest call first.  Because the interpreter is blocked at that point the copies are consistent with each other.

### DAP Hosting

The [Debug Adapter Protocol](https://microsoft.github.io/debug-adapter-protocol/) works much like the LSP described on the [Language Server](./language-server.md) page: the editor and the adapter exchange JSON-RPC requests, responses and events.  The difference is direction.  A language server mostly answers questions about text whereas a debug adapter controls a running programme, so it also pushes events such as `stopped` and `terminated` to the editor as the programme runs.

VS Code only ever starts the CLI binary with `director --adapter`, exactly as it starts `incantation` for the language server.  It has no visibility into the `Debugger` and `DebuggerHost` project split.  `DebugAdapterHost` builds the server and registers one handler class per DAP request:

|DAP Request|Handler Class|Description|
|-|-|-|
|`initialize`|`InitializeHandler`|Reports the adapter's capabilities, then sends the separate `initialized` event that tells the client it may start sending breakpoints.|
|`launch`|`LaunchHandler`|Starts a `DebugSession` for the programme and leaves it paused before the first statement.|
|`setBreakpoints`|`SetBreakpointsHandler`|Replaces the breakpoints for the file.|
|`configurationDone`|`ConfigurationDoneHandler`|Starts the programme running once the client has sent its breakpoints.|
|`continue`, `next`, `stepIn`, `stepOut`|`ContinueHandler`, `NextHandler`, `StepInHandler`, `StepOutHandler`|Resume the programme in the matching mode.|
|`pause`|`PauseHandler`|Pauses at the next statement.|
|`stackTrace`|`StackTraceHandler`|Returns the call stack from `GetCallStack()`.|
|`scopes`, `variables`|`ScopesHandler`, `VariablesHandler`|Return the scopes of a frame, then the variables in a scope.  `VariablesReferenceCodec` packs the frame and scope into the reference number the client passes back.|
|`evaluate`|`EvaluateHandler`|Evaluates a watch expression or Debug Console command in a paused frame.|
|`disconnect`|`DisconnectHandler`|Stops the session and ends the host process.|

The `threads` request has no typed handler in OmniSharp, so `DebugAdapterHost` answers it directly with a single thread, as a Topsy Turvy programme runs on one.

`DebugEventBridge` goes the other way.  It listens to the events of `DebugSession` and sends the matching DAP events to the client.  When a programme ends with an unhandled error it reports each diagnostic as error output and exits with code 1 as the CLI console does.

```mermaid
flowchart LR
    CLI["CLI"]
    VSC["VS Code (DAP)"]
    DH["DebuggerHost"]
    DS["DebugSession"]
    OBS["DebuggerExecutionObserver"]
    INT["Interpreter"]

    CLI --> DS
    VSC --> DH --> DS
    DS --> OBS
    OBS -. IExecutionObserver .-> INT
```
