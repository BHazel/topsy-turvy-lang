using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using BWHazel.TopsyTurvy.UtopIR.Ast;

namespace BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

/// <summary>
/// Emits a .NET assembly from a <see cref="UtopIRProgram"/> using <see cref="PersistedAssemblyBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// ### Assembly Structure
/// The emitter wraps every <see cref="UtopIRFunctionDefinition"/> in <see cref="UtopIRProgram.Functions"/>
/// in the minimum required .NET assembly structure:
/// * <c>AssemblyBuilder</c>: Sets the CLR assembly identity.
/// * <c>ModuleBuilder</c>: Creates a single module inside the assembly.
/// * Class <c>TypeBuilder</c>s: every function becomes a public static method on a public static class. A C#
///   <c>static class</c> compiles to exactly <c>TypeAttributes.Abstract | TypeAttributes.Sealed</c>,
///   the CLR way of forbidding instantiation, which is correct here since every method is static and
///   never needs an instance. The implicit <c>Opera</c> entry-point function is just another entry in
///   <see cref="UtopIRProgram.Functions"/>, not special-cased here, and lives on a class named "Opera".
///   The other functions go on the class named for them in <see cref="CilEmitOptions.FunctionClasses"/>,
///   or on "Opera" when they have no entry.  Classes are created on first use.
/// * Namespaces: the namespace segments of a UtopIR function name become .NET namespaces, nested inside
///   <see cref="CilEmitOptions.RootNamespace"/>. With no root namespace the assembly name is used when the
///   programme has no namespaced functions, and otherwise the hierarchy starts at the top level. The
///   "Opera" class, <c>Main</c> and <c>PointerHandle</c> always sit in the root itself. The method name is
///   the last segment of the UtopIR name.
/// * Function <c>MethodBuilder</c>s: defined in two passes (see <see cref="Emit"/>). The first pass
///   defines the signature of every function, so a forward reference or recursive call resolves to a
///   <see cref="MethodBuilder"/> regardless of declaration order. The second pass emits the body
///   of every function.
/// * CLR Entry Point <c>MethodBuilder</c>: a separate, hand-written <c>int Main(string[] args)</c>
///   method, a thin wrapper that calls the zero-parameter <c>Opera</c> function and returns its
///   <c>peer</c> result as the process exit code.
/// * Pointer Handle <c>TypeBuilder</c>: Defines the <c>PointerHandle</c> value type (see
///   <see cref="PointerHandleType"/>) used to represent every UtopIR pointer at runtime. It is a
///   managed handle, not a real CLR pointer or byref, so no <c>unsafe</c> code is involved anywhere
///   in this emitter. Defined unconditionally, even for programmes that declare no pointers, to keep
///   the structure of this method simple.
/// </para>
/// <para>
/// ### Local Variables
/// UtopIR virtual registers (<c>£name</c>) are lowered to CIL <see cref="LocalBuilder"/> locals tracked
/// in a <c>Dictionary&lt;string, LocalBuilder&gt;</c> keyed on the variable name without the <c>£</c> prefix.
/// Every <see cref="ILGenerator.DeclareLocal(Type)"/> call is paired with a
/// <see cref="CilGenerator.RegisterLocalName"/> call so the name for a UtopIR local can be recovered later
/// when producing IL source text: .NET metadata alone does not retain local names. Every one of these
/// maps (locals, their declared types, array element types, pointer pointee types, and labels) is
/// reset once per function, never shared across functions: Topsy Turvy functions are not closures
/// so no state from the body of one function, or from the top-level statements
/// of <c>Opera</c>, should leak into another.
/// </para>
/// <para>
/// ### Parameters
/// Function parameters are tracked separately from locals, in a <c>Dictionary&lt;string, int&gt;</c>
/// mapping each parameter name to its zero-based CLR argument index, and are loaded with <c>ldarg</c>
/// rather than <c>ldloc</c>: a parameter is never declared with <c>welcome</c> and has no
/// <see cref="LocalBuilder"/>.
/// </para>
/// <para>
/// ### Output Kinds
/// The emitter can be configured to produce different kinds of outputs, set in <see cref="CilEmitOptions"/> to constants
/// defined in <see cref="CilOutputKind"/>:
/// </para>
/// <para>
/// * <see cref="CilOutputKind"/><c>.Library</c>: Saves the assembly with no CLR entry point set, via
///   <see cref="PersistedAssemblyBuilder.Save(string)"/>, suitable for loading with reflection.
/// * <see cref="CilOutputKind"/><c>.Executable</c>: Generates metadata explicitly and builds the PE with
///   <see cref="ManagedPEBuilder"/>, registering <c>Opera.Main</c> as the CLR entry point and writing
///   a companion <c>runtimeconfig.json</c> so the output can be launched with <c>dotnet &lt;path&gt;</c>.
/// * <see cref="CilOutputKind"/><c>.IlSourceOnly</c>: Nothing is written to <see cref="CilEmitOptions.OutputPath"/>,
///   which is ignored, and only the IL text is returned in <see cref="CilEmitResult.IlSource"/>.
/// </para>
/// <para>
/// ### Referencing the Output
/// <see cref="PersistedAssemblyBuilder"/> is given the running <c>object</c> assembly as its core library, which
/// is the implementation assembly <c>System.Private.CoreLib</c>. Compilers only resolve the reference assembly
/// <c>System.Runtime</c>, so the finished bytes are passed through <see cref="CilReferenceAssemblyRetargeter"/>
/// before use. This applies to both <c>Library</c> and <c>Executable</c> output.
/// </para>
/// <para>
/// ### IL Source
/// Regardless of <see cref="CilOutputKind"/>, the type is always finalised and the assembly is always
/// serialized to an in-memory stream.  This in-memory copy is what feeds <see cref="CilGenerator.ToIlText"/>,
/// which disassembles the real, already-persisted bytes using _AsmResolver_ rather than reconstructing text
/// by hand.  This means an assembly is always built internally, even in <c>IlSourceOnly</c> mode: it is
/// simply never written to disk or returned to the caller in that mode.
/// </para>
/// <para>
/// ### Function Calls
/// <c>summon</c>/<c>summon.find</c> call functions listed in <see cref="CilEmitOptions.ExternalFunctions"/>.
/// By the time either instruction is emitted, this list also holds one <see cref="CilExternalFunction"/>
/// entry per user-defined <see cref="UtopIRFunctionDefinition"/>, added during Pass 1 and keyed by its
/// fully-qualified name, excluding the implicit <c>Opera</c> entry point. A <see cref="MethodBuilder"/>
/// is itself a <see cref="MethodInfo"/>, and the CIL <c>call</c> opcode resolves a same-module
/// <see cref="MethodBuilder"/> just as well as an external one, even before the body of that method
/// has been emitted. This means <see cref="EmitSummon"/>, <see cref="EmitSummonFind"/> and
/// <see cref="EmitHostInjectedArguments"/> need no separate code path for a user-defined callee:
/// * Each entry is plain reflection data: a real <see cref="MethodInfo"/> plus CLR parameter and return
///   types. An entry for a user-defined function always has an empty
///   <see cref="CilExternalFunction.HostInjectedParameterTypes"/> list.
/// * A function with a trailing host-injected parameter (see
///   <see cref="CilExternalFunction.HostInjectedParameterTypes"/>) is passed an instance from
///   <see cref="CilEmitOptions.HostInjectedServices"/>. The first call needing a given service type
///   constructs one and stores it in an emitter-owned local. Every later call needing that same type
///   reuses it.
/// * <see cref="ValidateExternalFunctionReferences"/> runs after Pass 1 has registered every
///   user-defined function, mirroring <see cref="ValidateLabelReferences"/>: a <c>summon</c> naming a
///   function absent from both the external catalogue and the functions of the programme is rejected
///   there, with a clear error.
/// </para>
/// </remarks>
public sealed class CilEmitter
{
    /// <summary>
    /// Emits the given UtopIR programme as a .NET assembly using the provided options.
    /// </summary>
    /// <param name="program">The UtopIR programme to emit.</param>
    /// <param name="options">The CLI emitter options.</param>
    /// <returns>A <see cref="CilEmitResult"/> carrying the readable IL listing for the emitted method body.</returns>
    /// <exception cref="NotSupportedException">Thrown when the programme contains a type or literal that is not supported by the emitter in this version.</exception>
    /// <remarks>
    /// <para>
    /// Runs in two passes over <see cref="UtopIRProgram.Functions"/>. Pass 1 defines every function
    /// signature before any body is emitted, so a forward reference or recursive call resolves to a
    /// real <see cref="MethodBuilder"/> regardless of declaration order: each user-defined function is
    /// registered as a <see cref="CilExternalFunction"/> alongside the real external catalogue, since a
    /// <see cref="MethodBuilder"/> is itself a <see cref="MethodInfo"/> and the CIL <c>call</c> opcode
    /// resolves a same-module <see cref="MethodBuilder"/> just as well as a real external
    /// <see cref="MethodInfo"/>, even before that method's own body has been emitted.
    /// </para>
    /// <para>
    /// Pass 2 emits the body of each function into its own <see cref="MethodBuilder"/>, with a
    /// completely fresh scope (locals, labels, array element types, pointer pointee types) per
    /// function, matching the transformer rule that functions are not closures.
    /// </para>
    /// </remarks>
    public CilEmitResult Emit(UtopIRProgram program, CilEmitOptions options)
    {
        AssemblyName assemblyName = new(options.AssemblyName);
        PersistedAssemblyBuilder assemblyBuilder = new(assemblyName, typeof(object).Assembly);
        ModuleBuilder moduleBuilder = assemblyBuilder.DefineDynamicModule(options.AssemblyName);

        string rootNamespace = this.ResolveRootNamespace(program, options);
        Dictionary<string, TypeBuilder> typeBuilders = [];
        TypeBuilder typeBuilder = this.GetOrDefineClass(moduleBuilder, typeBuilders, rootNamespace, "Opera");

        TypeBuilder pointerHandleTypeBuilder = moduleBuilder.DefineType(
            name: CilNaming.JoinNamespace([rootNamespace, "PointerHandle"]),
            attr: TypeAttributes.Public | TypeAttributes.SequentialLayout | TypeAttributes.Sealed,
            parent: typeof(ValueType));
        FieldBuilder pointerHandleContainerField = pointerHandleTypeBuilder.DefineField("Container", typeof(object), FieldAttributes.Public);
        FieldBuilder pointerHandleIndexField = pointerHandleTypeBuilder.DefineField("Index", typeof(int), FieldAttributes.Public);
        PointerHandleType pointerHandleType = new(pointerHandleTypeBuilder, pointerHandleContainerField, pointerHandleIndexField);

        CilGenerator cilGenerator = new();

        Dictionary<string, CilExternalFunction> externalFunctions = (options.ExternalFunctions ?? [])
            .ToDictionary(function => function.Name);

        Dictionary<Type, CilHostInjectedService> hostInjectedServices = (options.HostInjectedServices ?? [])
            .ToDictionary(service => service.ServiceType);

        this.ValidateLabelReferences(program);

        // Pass 1: define every function's signature before any body is emitted.
        Dictionary<string, MethodBuilder> functionMethods = [];
        foreach (UtopIRFunctionDefinition function in program.Functions)
        {
            Type[] parameterClrTypes = [.. function.Parameters.Select(parameter => this.MapTermTypeToClrType(parameter.Type))];
            Type returnClrType = function.ReturnType is UtopIRTermType returnType
                ? this.MapTermTypeToClrType(returnType)
                : typeof(void);

            (string classNamespace, string className, string methodName) = this.ResolveLayout(function.Name, rootNamespace, options);
            TypeBuilder functionTypeBuilder = this.GetOrDefineClass(moduleBuilder, typeBuilders, classNamespace, className);
            MethodBuilder method = functionTypeBuilder.DefineMethod(
                name: methodName,
                attributes: MethodAttributes.Public | MethodAttributes.Static,
                returnType: returnClrType,
                parameterTypes: parameterClrTypes);

            for (int i = 0; i < function.Parameters.Count; i++)
            {
                method.DefineParameter(i + 1, ParameterAttributes.None, function.Parameters[i].Name);
            }

            functionMethods[function.Name] = method;
            cilGenerator.RegisterMethod($"{CilNaming.JoinNamespace([classNamespace, className])}::{methodName}", function.Name);
            if (function.Name != "Opera")
            {
                externalFunctions[function.Name] = new CilExternalFunction(
                    function.Name,
                    method,
                    parameterClrTypes,
                    function.ReturnType is null ? null : returnClrType,
                    []);
            }
        }

        this.ValidateExternalFunctionReferences(program, externalFunctions);

        // Pass 2: emit the body of each function into its own MethodBuilder.
        bool hasExternalCalls = false;
        foreach (UtopIRFunctionDefinition function in program.Functions)
        {
            MethodBuilder method = functionMethods[function.Name];
            ILGenerator ilGenerator = method.GetILGenerator();
            cilGenerator.CurrentMethodName = $"{method.DeclaringType!.FullName}::{method.Name}";

            Dictionary<string, LocalBuilder> locals = [];
            Dictionary<string, UtopIRType> localTypes = [];
            Dictionary<string, UtopIRType> arrayElementTypes = [];
            Dictionary<string, UtopIRType> pointerPointeeTypes = [];
            Dictionary<string, Label> labels = [];
            Dictionary<Type, LocalBuilder> hostInjectedLocals = [];

            Dictionary<string, int> parameterIndexes = [];
            for (int i = 0; i < function.Parameters.Count; i++)
            {
                UtopIRFunctionParameter parameter = function.Parameters[i];
                parameterIndexes[parameter.Name] = i;
                localTypes[parameter.Name] = parameter.Type.Type;
                if (parameter.Type.ElementType is UtopIRType elementType)
                {
                    arrayElementTypes[parameter.Name] = elementType;
                }
            }

            this.EmitHostInjectedServicePrelude(function, ilGenerator, cilGenerator, externalFunctions, hostInjectedServices, hostInjectedLocals);

            bool hasReturn = false;
            foreach (UtopIRInstruction instruction in function.Body)
            {
                if (instruction is FindInstruction)
                {
                    hasReturn = true;
                }

                if (instruction is SummonInstruction or SummonFindInstruction)
                {
                    hasExternalCalls = true;
                }

                this.EmitInstruction(
                    instruction,
                    ilGenerator,
                    cilGenerator,
                    locals,
                    parameterIndexes,
                    localTypes,
                    arrayElementTypes,
                    pointerPointeeTypes,
                    pointerHandleType,
                    labels,
                    externalFunctions,
                    hostInjectedServices,
                    hostInjectedLocals,
                    function.ReturnType);
            }

            if (!hasReturn)
            {
                this.EmitDefaultReturn(function.ReturnType, ilGenerator);
            }
        }

        // The real CLR entry point: a thin wrapper calling the zero-parameter Opera function and
        // returning its peer result as the process exit code.
        MethodBuilder mainMethod = typeBuilder.DefineMethod(
            name: "Main",
            attributes: MethodAttributes.Public | MethodAttributes.Static,
            returnType: typeof(int),
            parameterTypes: [typeof(string[])]);
        mainMethod.DefineParameter(1, ParameterAttributes.None, "args");
        cilGenerator.RegisterMethod($"{typeBuilder.FullName}::Main", "Main");

        ILGenerator mainIlGenerator = mainMethod.GetILGenerator();
        mainIlGenerator.Emit(OpCodes.Call, functionMethods["Opera"]);
        mainIlGenerator.Emit(OpCodes.Ret);

        pointerHandleTypeBuilder.CreateType();
        foreach (TypeBuilder classBuilder in typeBuilders.Values)
        {
            classBuilder.CreateType();
        }

        // PersistedAssemblyBuilder throws "Cannot populate assembly metadata multiple times" if its
        // metadata is generated more than once, so the PE bytes must be produced exactly once here
        // and reused both for disassembly, via CilGenerator.ToIlText, and for the on-disk output,
        // never a second, separate Save()/GenerateMetadata() call.
        byte[] assemblyBytes = options.OutputKind == CilOutputKind.Executable
            ? this.BuildExecutablePeBytes(assemblyBuilder, mainMethod)
            : this.BuildLibraryPeBytes(assemblyBuilder);
        assemblyBytes = CilReferenceAssemblyRetargeter.Retarget(assemblyBytes);

        if (options.OutputKind == CilOutputKind.Executable)
        {
            File.WriteAllBytes(options.OutputPath, assemblyBytes);
            this.WriteRuntimeConfig(options.OutputPath);
        }
        else if (options.OutputKind == CilOutputKind.Library)
        {
            File.WriteAllBytes(options.OutputPath, assemblyBytes);
        }

        return new(cilGenerator.ToIlText(assemblyBytes), hasExternalCalls);
    }

    /// <summary>
    /// Emits a type-appropriate default return for a function whose body reached the end without an
    /// explicit <see cref="FindInstruction"/>.
    /// </summary>
    /// <remarks>
    /// For a void function this is just <c>ret</c>: reachable whenever a function has no
    /// <c>TO FIND</c> clause and simply falls off the end, which is common and not an error. For a
    /// non-void function this is a defensive fallback only, since the type checker already guarantees
    /// every code path ends in <c>AND SO I FIND</c>.
    /// </remarks>
    /// <param name="returnType">The declared return type of the function, or <c>null</c> for a void function.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    private void EmitDefaultReturn(UtopIRTermType? returnType, ILGenerator ilGenerator)
    {
        if (returnType is not UtopIRTermType type)
        {
            ilGenerator.Emit(OpCodes.Ret);
            return;
        }

        switch (type.Type)
        {
            case UtopIRType.Fathom:
                ilGenerator.Emit(OpCodes.Ldc_R8, 0.0);
                break;
            case UtopIRType.Foot:
                ilGenerator.Emit(OpCodes.Ldc_R4, 0.0f);
                break;
            case UtopIRType.Chancellor or UtopIRType.StandingChancellor:
                ilGenerator.Emit(OpCodes.Ldc_I8, 0L);
                break;
            case UtopIRType.Yarn or UtopIRType.Array:
                ilGenerator.Emit(OpCodes.Ldnull);
                break;
            default:
                ilGenerator.Emit(OpCodes.Ldc_I4_0);
                break;
        }

        ilGenerator.Emit(OpCodes.Ret);
    }

    /// <summary>
    /// Validates that every label referenced by a <see cref="SailInstruction"/>,
    /// <see cref="SailAlikeInstruction"/> or <see cref="SailUnlikeInstruction"/> has a matching
    /// <see cref="LabelInstruction"/> declared somewhere within the same function.
    /// </summary>
    /// <remarks>
    /// Without this check, a mistyped label name would surface as an opaque CLR metadata exception
    /// when <see cref="ILGenerator"/> finalises a branch to a <see cref="Label"/> that was never
    /// marked, rather than a clear UtopIR-level error naming the offending instruction. Labels are
    /// checked per function, not across the whole programme, since a label declared in one function
    /// is never a valid branch target from another.
    /// </remarks>
    /// <param name="program">The UtopIR programme to validate.</param>
    /// <exception cref="InvalidOperationException">Thrown when a branch instruction references a label with no matching declaration in the same function.</exception>
    private void ValidateLabelReferences(UtopIRProgram program)
    {
        foreach (UtopIRFunctionDefinition function in program.Functions)
        {
            HashSet<string> declaredLabels = [];
            foreach (UtopIRInstruction instruction in function.Body)
            {
                if (instruction is LabelInstruction label)
                {
                    declaredLabels.Add(label.Name.Name);
                }
            }

            foreach (UtopIRInstruction instruction in function.Body)
            {
                string? referencedLabel = instruction switch
                {
                    SailInstruction sail => sail.Label.Name,
                    SailAlikeInstruction sailAlike => sailAlike.Label.Name,
                    SailUnlikeInstruction sailUnlike => sailUnlike.Label.Name,
                    _ => null
                };

                if (referencedLabel is not null && !declaredLabels.Contains(referencedLabel))
                {
                    throw new InvalidOperationException(
                        $"Branch instruction references undeclared label '!{referencedLabel}' in function '&{function.Name}'.");
                }
            }
        }
    }

    /// <summary>
    /// Validates that every function referenced by a <see cref="SummonInstruction"/> or
    /// <see cref="SummonFindInstruction"/> has a matching <see cref="CilExternalFunction"/> in
    /// <paramref name="externalFunctions"/>.
    /// </summary>
    /// <remarks>
    /// Without this check an unresolvable function name would surface only as a <see cref="KeyNotFoundException"/> from deep
    /// inside <see cref="EmitSummon"/> or <see cref="EmitSummonFind"/>, rather than a clear, up-front UtopIR-level error
    /// naming the offending function. Run after Pass 1 has registered every user-defined function
    /// alongside the real external catalogue in <paramref name="externalFunctions"/>, so a call to
    /// either kind of function is accepted here.
    /// </remarks>
    /// <param name="program">The UtopIR programme to validate.</param>
    /// <param name="externalFunctions">The map from function name to its <see cref="CilExternalFunction"/> descriptor, including user-defined functions.</param>
    /// <exception cref="InvalidOperationException">Thrown when a <c>summon</c> or <c>summon.find</c> instruction references a function with no matching descriptor.</exception>
    private void ValidateExternalFunctionReferences(UtopIRProgram program, Dictionary<string, CilExternalFunction> externalFunctions)
    {
        foreach (UtopIRFunctionDefinition function in program.Functions)
        {
            foreach (UtopIRInstruction instruction in function.Body)
            {
                string? referencedFunction = instruction switch
                {
                    SummonInstruction summon => summon.Function.Name,
                    SummonFindInstruction summonFind => summonFind.Function.Name,
                    _ => null
                };

                if (referencedFunction is not null && !externalFunctions.ContainsKey(referencedFunction))
                {
                    throw new InvalidOperationException(
                        $"'summon'/'summon.find' instruction references unknown function '&{referencedFunction}'.");
                }
            }
        }
    }

    /// <summary>
    /// Works out the root namespace that every emitted type is placed in.
    /// </summary>
    /// <param name="program">The programme being emitted.</param>
    /// <param name="options">The emitter options.</param>
    /// <returns>The configured root namespace, or the assembly name when none is configured and the programme uses no namespaces, or empty otherwise.</returns>
    /// <remarks>
    /// A programme that does use namespaces and has no configured root keeps its namespace hierarchy at the top level.
    /// </remarks>
    private string ResolveRootNamespace(UtopIRProgram program, CilEmitOptions options)
    {
        if (!string.IsNullOrEmpty(options.RootNamespace))
        {
            return options.RootNamespace;
        }

        bool usesNamespaces = program.Functions.Any(function => function.Name.Contains(UtopIRKeywords.NamespaceDelimiter));
        return usesNamespaces
            ? string.Empty
            : CilNaming.ToNamespace(options.AssemblyName);
    }

    /// <summary>
    /// Works out which .NET namespace, class and method name a UtopIR function becomes.
    /// </summary>
    /// <param name="functionName">The full UtopIR function name, with any namespace segments joined by the namespace delimiter.</param>
    /// <param name="rootNamespace">The root namespace from <see cref="ResolveRootNamespace"/>.</param>
    /// <param name="options">The emitter options, which supply the class for each function.</param>
    /// <returns>The namespace, class name and method name.</returns>
    private (string Namespace, string ClassName, string MethodName) ResolveLayout(string functionName, string rootNamespace, CilEmitOptions options)
    {
        string[] segments = functionName.Split(UtopIRKeywords.NamespaceDelimiter);
        IEnumerable<string> namespaceParts = [rootNamespace, .. segments[..^1].Select(CilNaming.ToIdentifier)];
        string className = "Opera";
        if (functionName != "Opera" && options.FunctionClasses is not null && options.FunctionClasses.TryGetValue(functionName, out string? mappedClass))
        {
            className = mappedClass;
        }

        return (CilNaming.JoinNamespace(namespaceParts), className, segments[^1]);
    }

    /// <summary>
    /// Gets the type builder for a class, defining it the first time it is needed.
    /// </summary>
    /// <param name="moduleBuilder">The module that owns the type.</param>
    /// <param name="typeBuilders">The classes defined so far, keyed by full name.</param>
    /// <param name="classNamespace">The class namespace, which may be empty.</param>
    /// <param name="className">The class name.</param>
    /// <returns>The public static class builder.</returns>
    private TypeBuilder GetOrDefineClass(ModuleBuilder moduleBuilder, Dictionary<string, TypeBuilder> typeBuilders, string classNamespace, string className)
    {
        string fullName = CilNaming.JoinNamespace([classNamespace, className]);
        if (!typeBuilders.TryGetValue(fullName, out TypeBuilder? typeBuilder))
        {
            typeBuilder = moduleBuilder.DefineType(
                name: fullName,
                attr: TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
            typeBuilders[fullName] = typeBuilder;
        }

        return typeBuilder;
    }

    /// <summary>
    /// Saves the assembly as a .NET library with no entry point.
    /// </summary>
    /// <param name="assemblyBuilder">The assembly builder to serialise.</param>
    /// <returns>The full PE as a byte array.</returns>
    private byte[] BuildLibraryPeBytes(PersistedAssemblyBuilder assemblyBuilder)
    {
        using MemoryStream stream = new();
        assemblyBuilder.Save(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Saves the assembly as a .NET executable with an entry point.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The PE cannot be executed directly and must be run via the .NET toolchain, such as:
    /// </para>
    /// <code>
    /// dotnet programme.dll
    /// </code>
    /// <para>
    /// The process of setting the entry point follows:
    /// * Metadata is explicitly generated by calling <see cref="PersistedAssemblyBuilder.GenerateMetadata(out BlobBuilder, out BlobBuilder)"/>.
    /// * The <see cref="ManagedPEBuilder"/> is constructed with the entry point token obtained from the <c>Main</c> method <see cref="MethodBuilder.MetadataToken"/>.
    /// </para>
    /// </remarks>
    /// <param name="assemblyBuilder">The assembly builder to serialise.</param>
    /// <param name="mainMethod">The method to register as the CLR entry point.</param>
    /// <returns>The full PE as a byte array.</returns>
    private byte[] BuildExecutablePeBytes(PersistedAssemblyBuilder assemblyBuilder, MethodBuilder mainMethod)
    {
        MetadataBuilder metadataBuilder = assemblyBuilder.GenerateMetadata(out BlobBuilder ilStream, out BlobBuilder fieldData);

        ManagedPEBuilder peBuilder = new(
            header: PEHeaderBuilder.CreateExecutableHeader(),
            metadataRootBuilder: new(metadataBuilder),
            ilStream: ilStream,
            mappedFieldData: fieldData,
            entryPoint: MetadataTokens.MethodDefinitionHandle(mainMethod.MetadataToken));

        BlobBuilder peBlob = new();
        peBuilder.Serialize(peBlob);

        using MemoryStream stream = new();
        peBlob.WriteContentTo(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Writes a minimal <c>runtimeconfig.json</c> file alongside the saved assembly so the emitted
    /// executable can be launched with <c>dotnet &lt;path&gt;</c> as a framework-dependent app.
    /// </summary>
    /// <remarks>
    /// The file is saved with the same name as the assembly with a <c>.runtimeconfig.json</c> extension.
    /// The target framework moniker and framework version are both taken from the runtime running the emitter.
    /// </remarks>
    /// <param name="outputPath">The path of the emitted PE.</param>
    private void WriteRuntimeConfig(string outputPath)
    {
        string runtimeConfigurationPath = Path.ChangeExtension(outputPath, ".runtimeconfig.json");
        string frameworkVersion = Environment.Version.ToString(3);
        string targetFrameworkMoniker = $"net{Environment.Version.Major}.{Environment.Version.Minor}";
        string json = $$"""
            {
              "runtimeOptions": {
                "tfm": "{{targetFrameworkMoniker}}",
                "framework": {
                  "name": "Microsoft.NETCore.App",
                  "version": "{{frameworkVersion}}"
                }
              }
            }
            """;

        File.WriteAllText(runtimeConfigurationPath, json);
    }

    /// <summary>
    /// Dispatches a single UtopIR instruction to the appropriate emit method.
    /// </summary>
    /// <param name="instruction">The instruction to emit.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record UtopIR names for locals declared while emitting this instruction.</param>
    /// <param name="locals">The map from variable name (without <c>£</c>) to its <see cref="LocalBuilder"/> slot.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to its <see cref="UtopIRType"/> for type-context lookups.</param>
    /// <param name="arrayElementTypes">The map from array variable name to its declared element <see cref="UtopIRType"/>.</param>
    /// <param name="pointerPointeeTypes">The map from pointer variable name to its declared pointee <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    /// <param name="labels">The map from label name (without <c>!</c>) to its <see cref="Label"/>, lazily populated via <see cref="GetOrDefineLabel"/>.</param>
    /// <param name="externalFunctions">The map from function name to its <see cref="CilExternalFunction"/> descriptor.</param>
    /// <param name="hostInjectedServices">The map from host-injected service type to its <see cref="CilHostInjectedService"/> descriptor.</param>
    /// <param name="hostInjectedLocals">The map from host-injected service type to the local already holding an instance of it, lazily populated on first use.</param>
    /// <param name="returnType">The declared return type of the current function, or <c>null</c> if it is void.</param>
    private void EmitInstruction(
        UtopIRInstruction instruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> arrayElementTypes,
        Dictionary<string, UtopIRType> pointerPointeeTypes,
        PointerHandleType pointerHandleType,
        Dictionary<string, Label> labels,
        Dictionary<string, CilExternalFunction> externalFunctions,
        Dictionary<Type, CilHostInjectedService> hostInjectedServices,
        Dictionary<Type, LocalBuilder> hostInjectedLocals,
        UtopIRTermType? returnType)
    {
        switch (instruction)
        {
            case WelcomeInstruction welcome:
                this.EmitWelcome(welcome, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case AppointInstruction appoint:
                this.EmitAppoint(appoint, ilGenerator, locals, parameterIndexes, localTypes, pointerHandleType);
                break;
            case ArithmeticInstruction arithmetic:
                this.EmitArithmetic(arithmetic, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case BitwiseInstruction bitwise:
                this.EmitBitwise(bitwise, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case InvInstruction inv:
                this.EmitInv(inv, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case ComparisonInstruction comparison:
                this.EmitComparison(comparison, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case LogicalInstruction logical:
                this.EmitLogical(logical, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case HardlyInstruction hardly:
                this.EmitHardly(hardly, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case PrenticeInstruction prentice:
                this.EmitPrentice(prentice, ilGenerator, locals, parameterIndexes);
                break;
            case SummonInstruction summon:
                this.EmitSummon(summon, ilGenerator, cilGenerator, externalFunctions, hostInjectedServices, hostInjectedLocals);
                break;
            case SummonFindInstruction summonFind:
                this.EmitSummonFind(summonFind, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, externalFunctions, hostInjectedServices, hostInjectedLocals);
                break;
            case LeaveInstruction leave:
                this.EmitLeave(leave, ilGenerator, locals, parameterIndexes);
                break;
            case FindInstruction find:
                this.EmitFind(find, ilGenerator, locals, parameterIndexes, localTypes, returnType);
                break;
            case WereInstruction were:
                this.EmitWere(were, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case LabelInstruction label:
                this.EmitLabel(label, ilGenerator, labels);
                break;
            case SailInstruction sail:
                this.EmitSail(sail, ilGenerator, labels);
                break;
            case SailAlikeInstruction sailAlike:
                this.EmitSailAlike(sailAlike, ilGenerator, locals, parameterIndexes, labels);
                break;
            case SailUnlikeInstruction sailUnlike:
                this.EmitSailUnlike(sailUnlike, ilGenerator, locals, parameterIndexes, labels);
                break;
            case VictimYarnInstruction victimYarn:
                this.EmitVictimYarn(victimYarn, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes);
                break;
            case WelcomeListInstruction welcomeList:
                this.EmitWelcomeList(welcomeList, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, arrayElementTypes);
                break;
            case AppointVictimInstruction appointVictim:
                this.EmitAppointVictim(appointVictim, ilGenerator, locals, parameterIndexes, arrayElementTypes);
                break;
            case VictimListInstruction victimList:
                this.EmitVictimList(victimList, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, arrayElementTypes);
                break;
            case WelcomeGallerypicInstruction welcomeGallerypic:
                this.EmitWelcomeGallerypic(welcomeGallerypic, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, pointerPointeeTypes, pointerHandleType);
                break;
            case PicturetoInstruction pictureto:
                this.EmitPictureto(pictureto, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, arrayElementTypes, pointerPointeeTypes, pointerHandleType);
                break;
            case ViewfromInstruction viewfrom:
                this.EmitViewfrom(viewfrom, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, pointerPointeeTypes, pointerHandleType);
                break;
            case ViewtoInstruction viewto:
                this.EmitViewto(viewto, ilGenerator, locals, parameterIndexes, pointerPointeeTypes, pointerHandleType);
                break;
            case PointerArithmeticInstruction pointerArithmetic:
                this.EmitPointerArithmetic(pointerArithmetic, ilGenerator, cilGenerator, locals, parameterIndexes, localTypes, pointerPointeeTypes, pointerHandleType);
                break;
        }
    }

    /// <summary>
    /// Declares a CIL local variable for a <see cref="WelcomeInstruction"/>.
    /// </summary>
    /// <param name="welcome">The welcome instruction declaring the variable.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    private void EmitWelcome(
        WelcomeInstruction welcome,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        Type clrType = this.MapToClrType(welcome.Type);
        LocalBuilder local = ilGenerator.DeclareLocal(clrType);
        cilGenerator.RegisterLocalName(local, welcome.Target.Name);
        locals[welcome.Target.Name] = local;
        localTypes[welcome.Target.Name] = welcome.Type;
    }

    /// <summary>
    /// Emits CIL for an <see cref="AppointInstruction"/> by loading the value operand then storing it
    /// into the target local.
    /// </summary>
    /// <remarks>
    /// A <see cref="NaughtLiteral"/> value targeting a <see cref="UtopIRType.Pointer"/> variable is
    /// handled as a separate case: the emitted <c>PointerHandle</c> is a CIL value type, so it cannot
    /// be assigned a null reference via <c>ldnull</c>/<c>stloc</c> the way an array or <c>yarn</c> (both CLR
    /// reference types) can through the generic path below. Instead, <c>initobj</c> zeroes it, setting
    /// <c>Container</c> to <c>null</c>, matching the unassigned pointer representation that
    /// <see cref="EmitWelcomeGallerypic"/> already leaves a fresh <c>PointerHandle</c> local in. This
    /// branch is keyed on the target being declared as <see cref="UtopIRType.Pointer"/>, not on
    /// <c>naught</c> itself having any such type: <c>naught</c> is a plain CLR-level sentinel value
    /// usable against any of the pointer, array or <c>yarn</c> string target types.
    /// </remarks>
    /// <param name="appoint">The appoint instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    private void EmitAppoint(
        AppointInstruction appoint,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        PointerHandleType pointerHandleType)
    {
        LocalBuilder target = locals[appoint.Target.Name];

        if (appoint.Value is LiteralOperand { Value: NaughtLiteral }
            && localTypes.TryGetValue(appoint.Target.Name, out UtopIRType targetType)
            && targetType == UtopIRType.Pointer)
        {
            ilGenerator.Emit(OpCodes.Ldloca, target);
            ilGenerator.Emit(OpCodes.Initobj, pointerHandleType.Type);
            return;
        }

        this.EmitStackLoadOperand(appoint.Value, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Stloc, target);
    }

    /// <summary>
    /// Emits CIL for an <see cref="ArithmeticInstruction"/>.
    /// </summary>
    /// <remarks>
    /// The Transformer guarantees both operands always share the same type by this point by inserting
    /// a <see cref="WereInstruction"/> to widen the narrower operand beforehand when they originally
    /// differ: this is validated defensively here rather than trusted blindly, in case a future or
    /// hand-built <see cref="ArithmeticInstruction"/> reaches the emitter without going through the
    /// Transformer.
    /// </remarks>
    /// <param name="arithmeticInstruction">The arithmetic instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when the two operands have different inferred types.</exception>
    private void EmitArithmetic(
        ArithmeticInstruction arithmeticInstruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType operand1Type = this.InferOperandType(arithmeticInstruction.Operand1, localTypes);
        UtopIRType operand2Type = this.InferOperandType(arithmeticInstruction.Operand2, localTypes);
        if (operand1Type != operand2Type)
        {
            throw new InvalidOperationException(
                $"Arithmetic instruction targeting '£{arithmeticInstruction.Target.Name}' has mismatched " +
                $"operand types ('{operand1Type}' and '{operand2Type}').");
        }

        bool isFloatOperation = this.IsFloatOperation(arithmeticInstruction.Operation);
        if (isFloatOperation && !this.IsFloatType(operand1Type))
        {
            throw new InvalidOperationException(
                $"Floating-point arithmetic instruction targeting '£{arithmeticInstruction.Target.Name}' " +
                $"requires floating-point operands but was given '{operand1Type}'.");
        }

        if (!isFloatOperation && this.IsFloatType(operand1Type))
        {
            throw new InvalidOperationException(
                $"Integer arithmetic instruction targeting '£{arithmeticInstruction.Target.Name}' " +
                $"requires integer operands but was given '{operand1Type}'.");
        }

        // If the target local has not yet been declared, declare it using the operand type.
        // Arithmetic instructions in UtopIR can be thought of as "auto"-declaring the
        // target register.
        if (!locals.TryGetValue(arithmeticInstruction.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(operand1Type));
            cilGenerator.RegisterLocalName(declaredLocal, arithmeticInstruction.Target.Name);
            locals[arithmeticInstruction.Target.Name] = declaredLocal;
            localTypes[arithmeticInstruction.Target.Name] = operand1Type;
        }

        LocalBuilder target = declaredLocal;
        UtopIRType targetType = localTypes[arithmeticInstruction.Target.Name];

        if (arithmeticInstruction.Operation
            is UtopIRArithmeticOperation.Max
            or UtopIRArithmeticOperation.Min
            or UtopIRArithmeticOperation.MaxFloat
            or UtopIRArithmeticOperation.MinFloat)
        {
            this.EmitMaxMin(arithmeticInstruction.Operation, arithmeticInstruction.Operand1, arithmeticInstruction.Operand2, targetType, ilGenerator, locals, parameterIndexes);
        }
        else
        {
            this.EmitStackLoadOperand(arithmeticInstruction.Operand1, ilGenerator, locals, parameterIndexes);
            this.EmitStackLoadOperand(arithmeticInstruction.Operand2, ilGenerator, locals, parameterIndexes);
            this.EmitArithmeticOpcode(arithmeticInstruction.Operation, targetType, ilGenerator);
        }

        ilGenerator.Emit(OpCodes.Stloc, target);
    }

    /// <summary>
    /// Emits CIL for <c>max</c> or <c>min</c> by calling <c>Math.Max</c> or
    /// <c>Math.Min</c> respectively.
    /// </summary>
    /// <remarks>
    /// Narrow integer types (<c>short</c>, <c>sbyte</c>, <c>ushort</c>, <c>byte</c>) require an
    /// explicit narrowing conversion before the call because the CIL evaluation stack always widens
    /// them to <c>int32</c>.
    /// </remarks>
    /// <param name="arithmeticOperation">The arithmetic operations; must be <see cref="UtopIRArithmeticOperation.Max"/>, <see cref="UtopIRArithmeticOperation.Min"/>, <see cref="UtopIRArithmeticOperation.MaxFloat"/> or <see cref="UtopIRArithmeticOperation.MinFloat"/>.</param>
    /// <param name="operand1">The first operand.</param>
    /// <param name="operand2">The second operand.</param>
    /// <param name="type">The type of the target register, used to resolve the correct <see cref="Math"/> overload.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    private void EmitMaxMin(
        UtopIRArithmeticOperation arithmeticOperation,
        UtopIROperand operand1,
        UtopIROperand operand2,
        UtopIRType type,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes)
    {
        Type clrType = this.MapToClrType(type);
        string methodName = arithmeticOperation is UtopIRArithmeticOperation.Max or UtopIRArithmeticOperation.MaxFloat
            ? "Max"
            : "Min";

        this.EmitStackLoadOperand(operand1, ilGenerator, locals, parameterIndexes);
        this.EmitConversion(type, ilGenerator);
        this.EmitStackLoadOperand(operand2, ilGenerator, locals, parameterIndexes);
        this.EmitConversion(type, ilGenerator);

        MethodInfo mathMethod = typeof(Math).GetMethod(methodName, [clrType, clrType])
            ?? throw new InvalidOperationException(
                $"Math.{methodName}({clrType.Name}, {clrType.Name}) could not be resolved.");

        ilGenerator.Emit(OpCodes.Call, mathMethod);
    }

    /// <summary>
    /// Emits CIL for a <see cref="BitwiseInstruction"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both operands must share the same integer type.  An undeclared target register is
    /// auto-declared with the operand type.
    /// </para>
    /// <para>
    /// For the shift operations, CIL requires the shift amount on the stack as an <c>int32</c>
    /// or native int regardless of the value width, so a <c>conv.i4</c> is emitted after
    /// loading the second operand when the operand type is 64-bit.
    /// </para>
    /// </remarks>
    /// <param name="bitwiseInstruction">The bitwise instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when the operands have different inferred types or are not integer types.</exception>
    private void EmitBitwise(
        BitwiseInstruction bitwiseInstruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType operand1Type = this.InferOperandType(bitwiseInstruction.Operand1, localTypes);
        UtopIRType operand2Type = this.InferOperandType(bitwiseInstruction.Operand2, localTypes);
        if (operand1Type != operand2Type)
        {
            throw new InvalidOperationException(
                $"Bitwise instruction targeting '£{bitwiseInstruction.Target.Name}' has mismatched " +
                $"operand types ('{operand1Type}' and '{operand2Type}').");
        }

        if (!this.IsIntegerType(operand1Type))
        {
            throw new InvalidOperationException(
                $"Bitwise instruction targeting '£{bitwiseInstruction.Target.Name}' " +
                $"requires integer operands but was given '{operand1Type}'.");
        }

        if (!locals.TryGetValue(bitwiseInstruction.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(operand1Type));
            cilGenerator.RegisterLocalName(declaredLocal, bitwiseInstruction.Target.Name);
            locals[bitwiseInstruction.Target.Name] = declaredLocal;
            localTypes[bitwiseInstruction.Target.Name] = operand1Type;
        }

        LocalBuilder target = declaredLocal;
        UtopIRType targetType = localTypes[bitwiseInstruction.Target.Name];
        bool isShift = bitwiseInstruction.Operation is UtopIRBitwiseOperation.TransUp or UtopIRBitwiseOperation.TransDown;

        this.EmitStackLoadOperand(bitwiseInstruction.Operand1, ilGenerator, locals, parameterIndexes);
        this.EmitStackLoadOperand(bitwiseInstruction.Operand2, ilGenerator, locals, parameterIndexes);
        if (isShift && this.Is64BitType(operand1Type))
        {
            ilGenerator.Emit(OpCodes.Conv_I4);
        }

        this.EmitBitwiseOpcode(bitwiseInstruction.Operation, targetType, ilGenerator);
        ilGenerator.Emit(OpCodes.Stloc, target);
    }

    /// <summary>
    /// Emits CIL for an <see cref="InvInstruction"/> by loading the operand, applying <c>not</c>
    /// and storing the result into the target local.
    /// </summary>
    /// <remarks>
    /// An undeclared target register is auto-declared with the operand type.
    /// </remarks>
    /// <param name="invInstruction">The inv instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when the operand is not an integer type.</exception>
    private void EmitInv(
        InvInstruction invInstruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType operandType = this.InferOperandType(invInstruction.Operand, localTypes);
        if (!this.IsIntegerType(operandType))
        {
            throw new InvalidOperationException(
                $"Bitwise NOT instruction targeting '£{invInstruction.Target.Name}' " +
                $"requires an integer operand but was given '{operandType}'.");
        }

        if (!locals.TryGetValue(invInstruction.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(operandType));
            cilGenerator.RegisterLocalName(declaredLocal, invInstruction.Target.Name);
            locals[invInstruction.Target.Name] = declaredLocal;
            localTypes[invInstruction.Target.Name] = operandType;
        }

        this.EmitStackLoadOperand(invInstruction.Operand, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Not);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Emits CIL for a <see cref="ComparisonInstruction"/>.
    /// </summary>
    /// <remarks>
    /// The target local is always declared as <see cref="bool"/> regardless of the
    /// operand type, since a comparison result is always <c>decree</c>.
    /// </remarks>
    /// <param name="comparisonInstruction">The comparison instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when the two operands have different inferred types.</exception>
    private void EmitComparison(
        ComparisonInstruction comparisonInstruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType operand1Type = this.InferOperandType(comparisonInstruction.Operand1, localTypes);
        UtopIRType operand2Type = this.InferOperandType(comparisonInstruction.Operand2, localTypes);
        if (operand1Type != operand2Type)
        {
            throw new InvalidOperationException(
                $"Comparison instruction targeting '£{comparisonInstruction.Target.Name}' has mismatched " +
                $"operand types ('{operand1Type}' and '{operand2Type}').");
        }

        if (!locals.TryGetValue(comparisonInstruction.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(UtopIRType.Decree));
            cilGenerator.RegisterLocalName(declaredLocal, comparisonInstruction.Target.Name);
            locals[comparisonInstruction.Target.Name] = declaredLocal;
            localTypes[comparisonInstruction.Target.Name] = UtopIRType.Decree;
        }

        this.EmitStackLoadOperand(comparisonInstruction.Operand1, ilGenerator, locals, parameterIndexes);
        this.EmitStackLoadOperand(comparisonInstruction.Operand2, ilGenerator, locals, parameterIndexes);
        this.EmitComparisonOpcode(comparisonInstruction.Operation, operand1Type, ilGenerator);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Emits CIL for a <see cref="LogicalInstruction"/>.
    /// </summary>
    /// <remarks>
    /// A CIL <see cref="bool"/> is always a 0/1 <c>int32</c> on the evaluation stack, so bitwise
    /// <c>and</c>/<c>or</c> on the two operands is equivalent to logical <c>and</c>/<c>or</c>.
    /// </remarks>
    /// <param name="logicalInstruction">The logical instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when either operand is not of the <c>decree</c> type.</exception>
    private void EmitLogical(
        LogicalInstruction logicalInstruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType operand1Type = this.InferOperandType(logicalInstruction.Operand1, localTypes);
        UtopIRType operand2Type = this.InferOperandType(logicalInstruction.Operand2, localTypes);
        if (!this.IsDecreeType(operand1Type) || !this.IsDecreeType(operand2Type))
        {
            throw new InvalidOperationException(
                $"Logical instruction targeting '£{logicalInstruction.Target.Name}' requires " +
                $"decree operands but was given '{operand1Type}' and '{operand2Type}'.");
        }

        if (!locals.TryGetValue(logicalInstruction.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(UtopIRType.Decree));
            cilGenerator.RegisterLocalName(declaredLocal, logicalInstruction.Target.Name);
            locals[logicalInstruction.Target.Name] = declaredLocal;
            localTypes[logicalInstruction.Target.Name] = UtopIRType.Decree;
        }

        this.EmitStackLoadOperand(logicalInstruction.Operand1, ilGenerator, locals, parameterIndexes);
        this.EmitStackLoadOperand(logicalInstruction.Operand2, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(logicalInstruction.Operation == UtopIRLogicalOperation.Both
            ? OpCodes.And
            : OpCodes.Or);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Emits CIL for a <see cref="HardlyInstruction"/> by loading the operand, negating it via the
    /// <c>x == false</c> idiom, and storing the result into the target local.
    /// </summary>
    /// <param name="hardlyInstruction">The hardly instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when the operand is not of the <c>decree</c> type.</exception>
    private void EmitHardly(
        HardlyInstruction hardlyInstruction,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType operandType = this.InferOperandType(hardlyInstruction.Operand, localTypes);
        if (!this.IsDecreeType(operandType))
        {
            throw new InvalidOperationException(
                $"Hardly instruction targeting '£{hardlyInstruction.Target.Name}' " +
                $"requires a decree operand but was given '{operandType}'.");
        }

        if (!locals.TryGetValue(hardlyInstruction.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(UtopIRType.Decree));
            cilGenerator.RegisterLocalName(declaredLocal, hardlyInstruction.Target.Name);
            locals[hardlyInstruction.Target.Name] = declaredLocal;
            localTypes[hardlyInstruction.Target.Name] = UtopIRType.Decree;
        }

        this.EmitStackLoadOperand(hardlyInstruction.Operand, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Ldc_I4_0);
        ilGenerator.Emit(OpCodes.Ceq);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Emits CIL for a <see cref="PrenticeInstruction"/> pushing the operand value onto the
    /// evaluation stack.
    /// </summary>
    /// <param name="prentice">The prentice instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    private void EmitPrentice(
        PrenticeInstruction prentice,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes)
    {
        this.EmitStackLoadOperand(prentice.Value, ilGenerator, locals, parameterIndexes);
    }

    /// <summary>
    /// Emits CIL for a <see cref="SummonInstruction"/> calling a void external function.
    /// </summary>
    /// <remarks>
    /// The preceding <see cref="PrenticeInstruction"/>s have already left the language-level arguments
    /// on the evaluation stack in declaration order, so this only needs to push any trailing
    /// host-injected arguments and emit the <c>call</c>. A <c>SUMMON</c> used as a bare statement in
    /// Topsy Turvy discards the result of a value-returning function with only a checker warning, never
    /// an error, so a non-<c>void</c> <see cref="CilExternalFunction.ReturnType"/> is a real, reachable
    /// case here, not a defensive one: its value is popped to keep the evaluation stack balanced.
    /// </remarks>
    /// <param name="summon">The summon instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for any newly declared host-injected local.</param>
    /// <param name="externalFunctions">The map from function name to its <see cref="CilExternalFunction"/> descriptor.</param>
    /// <param name="hostInjectedServices">The map from host-injected service type to its <see cref="CilHostInjectedService"/> descriptor.</param>
    /// <param name="hostInjectedLocals">The map from host-injected service type to the local already holding an instance of it, lazily populated on first use.</param>
    private void EmitSummon(
        SummonInstruction summon,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, CilExternalFunction> externalFunctions,
        Dictionary<Type, CilHostInjectedService> hostInjectedServices,
        Dictionary<Type, LocalBuilder> hostInjectedLocals)
    {
        CilExternalFunction function = externalFunctions[summon.Function.Name];
        this.EmitHostInjectedArguments(function, ilGenerator, cilGenerator, hostInjectedServices, hostInjectedLocals);
        ilGenerator.Emit(OpCodes.Call, function.Method);

        if (function.ReturnType is not null)
        {
            ilGenerator.Emit(OpCodes.Pop);
        }
    }

    /// <summary>
    /// Emits CIL for a <see cref="SummonFindInstruction"/> calling a value-returning external function
    /// and storing its result into the target local.
    /// </summary>
    /// <remarks>
    /// The target local is auto-declared from <see cref="CilExternalFunction.ReturnType"/> if not
    /// already <c>welcome</c>d.
    /// </remarks>
    /// <param name="summonFind">The summon.find instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for any newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="externalFunctions">The map from function name to its <see cref="CilExternalFunction"/> descriptor.</param>
    /// <param name="hostInjectedServices">The map from host-injected service type to its <see cref="CilHostInjectedService"/> descriptor.</param>
    /// <param name="hostInjectedLocals">The map from host-injected service type to the local already holding an instance of it, lazily populated on first use.</param>
    /// <exception cref="InvalidOperationException">Thrown when the resolved function is void.</exception>
    private void EmitSummonFind(
        SummonFindInstruction summonFind,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, CilExternalFunction> externalFunctions,
        Dictionary<Type, CilHostInjectedService> hostInjectedServices,
        Dictionary<Type, LocalBuilder> hostInjectedLocals)
    {
        CilExternalFunction function = externalFunctions[summonFind.Function.Name];
        if (function.ReturnType is null)
        {
            throw new InvalidOperationException(
                $"Function '{summonFind.Function.Name}' is void and cannot be used with 'summon.find'.");
        }

        this.EmitHostInjectedArguments(function, ilGenerator, cilGenerator, hostInjectedServices, hostInjectedLocals);
        ilGenerator.Emit(OpCodes.Call, function.Method);

        if (!locals.TryGetValue(summonFind.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(function.ReturnType);
            cilGenerator.RegisterLocalName(declaredLocal, summonFind.Target.Name);
            locals[summonFind.Target.Name] = declaredLocal;
            localTypes[summonFind.Target.Name] = this.MapClrTypeToUtopIRType(function.ReturnType);
        }

        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Eagerly constructs one instance of every host-injected service type needed anywhere in a
    /// function body, unconditionally at the top of the method, before any other instruction is
    /// emitted.
    /// </summary>
    /// <remarks>
    /// A function body is not straight-line: a <c>summon</c>/<c>summon.find</c> needing a host-injected
    /// service can sit inside a branch (an <c>IN WHICH CAPACITY?</c> case, an <c>IF</c>) that is not the
    /// first one emitted. Constructing the service lazily, right before the first call site reached
    /// during code generation, only initialises the shared local along the code path that call site
    /// sits on: if a different branch is the one actually taken at runtime, its <c>ldloc</c> reads an
    /// uninitialised (<c>null</c>, for a reference type) local. Scanning the whole body up front and
    /// constructing every needed service before branching begins means <see cref="EmitHostInjectedArguments"/>
    /// always finds its local already populated, regardless of which branch runs.
    /// </remarks>
    /// <param name="function">The function whose body is about to be emitted.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for each newly declared local.</param>
    /// <param name="externalFunctions">The map from function name to its <see cref="CilExternalFunction"/> descriptor.</param>
    /// <param name="hostInjectedServices">The map from host-injected service type to its <see cref="CilHostInjectedService"/> descriptor.</param>
    /// <param name="hostInjectedLocals">The map from host-injected service type to the local holding an instance of it, populated here.</param>
    private void EmitHostInjectedServicePrelude(
        UtopIRFunctionDefinition function,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, CilExternalFunction> externalFunctions,
        Dictionary<Type, CilHostInjectedService> hostInjectedServices,
        Dictionary<Type, LocalBuilder> hostInjectedLocals)
    {
        foreach (UtopIRInstruction instruction in function.Body)
        {
            string? calleeName = instruction switch
            {
                SummonInstruction summon => summon.Function.Name,
                SummonFindInstruction summonFind => summonFind.Function.Name,
                _ => null
            };

            if (calleeName is null || !externalFunctions.TryGetValue(calleeName, out CilExternalFunction? callee))
            {
                continue;
            }

            foreach (Type serviceType in callee.HostInjectedParameterTypes)
            {
                if (hostInjectedLocals.ContainsKey(serviceType))
                {
                    continue;
                }

                CilHostInjectedService service = hostInjectedServices[serviceType];
                LocalBuilder serviceLocal = ilGenerator.DeclareLocal(serviceType);
                cilGenerator.RegisterLocalName(serviceLocal, $"_host_{serviceType.Name}");
                ilGenerator.Emit(OpCodes.Newobj, service.ServiceConstructor);
                ilGenerator.Emit(OpCodes.Stloc, serviceLocal);
                hostInjectedLocals[serviceType] = serviceLocal;
            }
        }
    }

    /// <summary>
    /// Loads one instance of each of a <see cref="CilExternalFunction"/> trailing host-injected
    /// parameters onto the evaluation stack, in order.
    /// </summary>
    /// <remarks>
    /// Every needed service instance is already constructed by <see cref="EmitHostInjectedServicePrelude"/>
    /// before the body is emitted, so <paramref name="hostInjectedLocals"/> is expected to already hold
    /// an entry for each of <paramref name="function"/> <see cref="CilExternalFunction.HostInjectedParameterTypes"/>
    /// instance.
    /// </remarks>
    /// <param name="function">The external function about to be called.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for any newly declared local.</param>
    /// <param name="hostInjectedServices">The map from host-injected service type to its <see cref="CilHostInjectedService"/> descriptor.</param>
    /// <param name="hostInjectedLocals">The map from host-injected service type to the local already holding an instance of it.</param>
    /// <exception cref="KeyNotFoundException">Thrown when <paramref name="function"/> needs a host-injected service with no matching descriptor in <paramref name="hostInjectedServices"/>.</exception>
    private void EmitHostInjectedArguments(
        CilExternalFunction function,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<Type, CilHostInjectedService> hostInjectedServices,
        Dictionary<Type, LocalBuilder> hostInjectedLocals)
    {
        foreach (Type serviceType in function.HostInjectedParameterTypes)
        {
            if (!hostInjectedLocals.TryGetValue(serviceType, out LocalBuilder? serviceLocal))
            {
                CilHostInjectedService service = hostInjectedServices[serviceType];
                serviceLocal = ilGenerator.DeclareLocal(serviceType);
                cilGenerator.RegisterLocalName(serviceLocal, $"_host_{serviceType.Name}");
                ilGenerator.Emit(OpCodes.Newobj, service.ServiceConstructor);
                ilGenerator.Emit(OpCodes.Stloc, serviceLocal);
                hostInjectedLocals[serviceType] = serviceLocal;
            }

            ilGenerator.Emit(OpCodes.Ldloc, serviceLocal);
        }
    }

    /// <summary>
    /// Emits CIL for a <see cref="LeaveInstruction"/> popping the top of the evaluation stack into
    /// the target local.
    /// </summary>
    /// <param name="leave">The leave instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    private void EmitLeave(
        LeaveInstruction leave,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes)
    {
        ilGenerator.Emit(OpCodes.Stloc, locals[leave.Target.Name]);
    }

    /// <summary>
    /// Emits CIL for a <see cref="WereInstruction"/> by loading the source operand, converting it to
    /// the declared destination type and storing it into the target local.
    /// </summary>
    /// <param name="were">The were instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for an auto-declared target local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="NotSupportedException">Thrown when the source operand is a <c>Yarn</c>, <c>Decree</c>, <c>Array</c> or <c>Pointer</c>, none of which convert to a number by reinterpreting bits.</exception>
    private void EmitWere(
        WereInstruction were,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        UtopIRType sourceType = this.InferOperandType(were.Value, localTypes);
        if (sourceType is UtopIRType.Yarn or UtopIRType.Decree or UtopIRType.Array or UtopIRType.Pointer)
        {
            throw new NotSupportedException(
                $"'were' cannot cast from '{sourceType}' in this version: {were.Value} has no numeric representation to convert via a CIL 'conv.*' opcode, which would otherwise silently reinterpret its reference bits as a number.");
        }

        this.EmitStackLoadOperand(were.Value, ilGenerator, locals, parameterIndexes);
        this.EmitConversion(were.Type, ilGenerator);

        if (!locals.TryGetValue(were.Target.Name, out LocalBuilder? target))
        {
            target = ilGenerator.DeclareLocal(this.MapToClrType(were.Type));
            cilGenerator.RegisterLocalName(target, were.Target.Name);
            locals[were.Target.Name] = target;
        }

        localTypes[were.Target.Name] = were.Type;
        ilGenerator.Emit(OpCodes.Stloc, target);
    }

    /// <summary>
    /// Emits CIL for a <see cref="VictimYarnInstruction"/> by loading the <c>yarn</c> string value and the
    /// 1-based index converted to 0-based, then calling <c>string.get_Chars(int)</c> via <c>callvirt</c>.
    /// </summary>
    /// <remarks>
    /// An undeclared target register is auto-declared as <see cref="UtopIRType.Stitch"/>.
    /// </remarks>
    /// <param name="victimYarn">The victim.yarn instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for an auto-declared target local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown when <c>string.get_Chars(int)</c> cannot be resolved via reflection.</exception>
    private void EmitVictimYarn(
        VictimYarnInstruction victimYarn,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes)
    {
        if (!locals.TryGetValue(victimYarn.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(UtopIRType.Stitch));
            cilGenerator.RegisterLocalName(declaredLocal, victimYarn.Target.Name);
            locals[victimYarn.Target.Name] = declaredLocal;
            localTypes[victimYarn.Target.Name] = UtopIRType.Stitch;
        }

        this.EmitStackLoadOperand(victimYarn.YarnString, ilGenerator, locals, parameterIndexes);
        this.EmitStackLoadOperand(victimYarn.Index, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Ldc_I4_1);
        ilGenerator.Emit(OpCodes.Sub);

        MethodInfo getCharsMethod = typeof(string).GetMethod("get_Chars", [typeof(int)])
            ?? throw new InvalidOperationException("'string.get_Chars(int)' could not be resolved.");
        ilGenerator.Emit(OpCodes.Callvirt, getCharsMethod);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Declares a CIL local variable for a <see cref="WelcomeListInstruction"/> and allocates a CLR
    /// array of the declared element type and size via <c>newarr</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="WelcomeListInstruction.Size"/> is loaded like any other <see cref="UtopIROperand"/>, since it may
    /// be a compile-time <see cref="LiteralOperand"/> or a <see cref="VariableOperand"/> already holding the desired
    /// length; <c>newarr</c> requires an <c>int32</c> on the stack, which is exactly what both operand shapes push
    /// for a <c>peer</c>-typed size, the only size type the type checker allows.
    /// </remarks>
    /// <param name="welcomeList">The welcome.list instruction declaring the array variable.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="arrayElementTypes">The map from array variable name to its declared element <see cref="UtopIRType"/>.</param>
    private void EmitWelcomeList(
        WelcomeListInstruction welcomeList,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> arrayElementTypes)
    {
        Type elementClrType = this.MapToClrType(welcomeList.ElementType);

        this.EmitStackLoadOperand(welcomeList.Size, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Newarr, elementClrType);

        LocalBuilder local = ilGenerator.DeclareLocal(elementClrType.MakeArrayType());
        cilGenerator.RegisterLocalName(local, welcomeList.Target.Name);
        ilGenerator.Emit(OpCodes.Stloc, local);

        locals[welcomeList.Target.Name] = local;
        localTypes[welcomeList.Target.Name] = UtopIRType.Array;
        arrayElementTypes[welcomeList.Target.Name] = welcomeList.ElementType;
    }

    /// <summary>
    /// Emits CIL for an <see cref="AppointVictimInstruction"/> by loading the array, the 1-based index
    /// converted to 0-based, and the value, then storing via the element type <c>stelem.*</c> opcode.
    /// </summary>
    /// <param name="appointVictim">The appoint.victim instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="arrayElementTypes">The map from array variable name to its declared element <see cref="UtopIRType"/>.</param>
    private void EmitAppointVictim(
        AppointVictimInstruction appointVictim,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> arrayElementTypes)
    {
        UtopIRType elementType = arrayElementTypes[appointVictim.Array.Name];

        this.EmitLoadValueByName(appointVictim.Array.Name, ilGenerator, locals, parameterIndexes);
        this.EmitStackLoadOperand(appointVictim.Index, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Ldc_I4_1);
        ilGenerator.Emit(OpCodes.Sub);
        this.EmitStackLoadOperand(appointVictim.Value, ilGenerator, locals, parameterIndexes);
        this.EmitArrayElementStoreOpcode(elementType, ilGenerator);
    }

    /// <summary>
    /// Emits CIL for a <see cref="VictimListInstruction"/> by loading the array and the 1-based index
    /// converted to 0-based, then loading via the element type <c>ldelem.*</c> opcode.
    /// </summary>
    /// <remarks>
    /// An undeclared target register is auto-declared with the array element type.
    /// </remarks>
    /// <param name="victimList">The victim.list instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for an auto-declared target local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="arrayElementTypes">The map from array variable name to its declared element <see cref="UtopIRType"/>.</param>
    private void EmitVictimList(
        VictimListInstruction victimList,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> arrayElementTypes)
    {
        UtopIRType elementType = arrayElementTypes[victimList.Array.Name];

        if (!locals.TryGetValue(victimList.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(elementType));
            cilGenerator.RegisterLocalName(declaredLocal, victimList.Target.Name);
            locals[victimList.Target.Name] = declaredLocal;
            localTypes[victimList.Target.Name] = elementType;
        }

        this.EmitLoadValueByName(victimList.Array.Name, ilGenerator, locals, parameterIndexes);
        this.EmitStackLoadOperand(victimList.Index, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Ldc_I4_1);
        ilGenerator.Emit(OpCodes.Sub);
        this.EmitArrayElementLoadOpcode(elementType, ilGenerator);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
    }

    /// <summary>
    /// Declares a CIL local variable of the emitted <c>PointerHandle</c> type for a
    /// <see cref="WelcomeGallerypicInstruction"/>.
    /// </summary>
    /// <remarks>
    /// The local is left unset (a zero-initialised <c>PointerHandle</c>, <c>Container == null</c>)
    /// until a <see cref="PicturetoInstruction"/> assigns it. This is the same representation a
    /// <c>naught</c>-appointed pointer ends up with.  Dereferencing it before assignment is an
    /// accepted, documented limitation: it does not produce a graceful runtime error.
    /// </remarks>
    /// <param name="welcomeGallerypic">The welcome.gallerypic instruction declaring the pointer variable.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for the newly declared local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="pointerPointeeTypes">The map from pointer variable name to its declared pointee <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    private void EmitWelcomeGallerypic(
        WelcomeGallerypicInstruction welcomeGallerypic,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> pointerPointeeTypes,
        PointerHandleType pointerHandleType)
    {
        LocalBuilder local = ilGenerator.DeclareLocal(pointerHandleType.Type);
        cilGenerator.RegisterLocalName(local, welcomeGallerypic.Target.Name);
        locals[welcomeGallerypic.Target.Name] = local;
        localTypes[welcomeGallerypic.Target.Name] = UtopIRType.Pointer;
        pointerPointeeTypes[welcomeGallerypic.Target.Name] = welcomeGallerypic.PointeeType;
    }

    /// <summary>
    /// Emits CIL for a <see cref="PicturetoInstruction"/> by constructing a <c>PointerHandle</c>
    /// whose <c>Container</c> is the addressed array or <c>yarn</c> and whose <c>Index</c> is <c>0</c>
    /// (a pointer always initially refers to the first element or character).
    /// </summary>
    /// <remarks>
    /// An undeclared target register is auto-declared as a <c>PointerHandle</c>, the same as
    /// <see cref="EmitVictimYarn"/> auto-declares its target: this is the shape a
    /// <see cref="PicturetoInstruction"/> targeting a fresh temporary register takes. Addressing a
    /// plain scalar variable is not yet supported: a scalar CIL local has no stable, referenceable
    /// storage a <c>PointerHandle</c> can point at without turning every scalar variable into a
    /// heap-allocated box,
    /// </remarks>
    /// <param name="pictureto">The pictureto instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for an auto-declared target local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="arrayElementTypes">The map from array variable name to its declared element <see cref="UtopIRType"/>.</param>
    /// <param name="pointerPointeeTypes">The map from pointer variable name to its declared pointee <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    /// <exception cref="NotSupportedException">Thrown when <see cref="PicturetoInstruction.Pointee"/> is a plain scalar variable.</exception>
    private void EmitPictureto(
        PicturetoInstruction pictureto,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> arrayElementTypes,
        Dictionary<string, UtopIRType> pointerPointeeTypes,
        PointerHandleType pointerHandleType)
    {
        UtopIRType pointeeVariableType = localTypes[pictureto.Pointee.Name];
        UtopIRType pointeeType = pointeeVariableType switch
        {
            UtopIRType.Array => arrayElementTypes[pictureto.Pointee.Name],
            UtopIRType.Yarn => UtopIRType.Stitch,
            _ => throw new NotSupportedException(
                $"'pictureto' targeting a plain scalar variable ('£{pictureto.Pointee.Name}') is not yet supported by the CIL emitter; only array and yarn pointees are supported.")
        };

        if (!locals.TryGetValue(pictureto.Target.Name, out LocalBuilder? handleLocal))
        {
            handleLocal = ilGenerator.DeclareLocal(pointerHandleType.Type);
            cilGenerator.RegisterLocalName(handleLocal, pictureto.Target.Name);
            locals[pictureto.Target.Name] = handleLocal;
            localTypes[pictureto.Target.Name] = UtopIRType.Pointer;
        }

        pointerPointeeTypes[pictureto.Target.Name] = pointeeType;

        LocalBuilder pointeeLocal = locals[pictureto.Pointee.Name];

        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldloc, pointeeLocal);
        ilGenerator.Emit(OpCodes.Stfld, pointerHandleType.Container);

        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldc_I4_0);
        ilGenerator.Emit(OpCodes.Stfld, pointerHandleType.Index);
    }

    /// <summary>
    /// Emits CIL for a <see cref="ViewfromInstruction"/> by reading the <c>PointerHandle</c> of the
    /// pointer and, depending on whether <c>Container</c> is a <c>string</c> or an array, dereferencing
    /// via <c>string.get_Chars(int)</c> or the <c>ldelem.*</c> opcode of the pointee type.
    /// </summary>
    /// <remarks>
    /// The branch between the two forms is resolved at runtime via <c>isinst string</c> on the
    /// <c>Container</c> field of the handle, since the pointee type of the pointer variable
    /// (<c>stitch</c>) alone cannot distinguish a pointer into a <c>yarn</c> from a pointer into an
    /// array of <c>stitch</c>: only the runtime value of <c>Container</c> can. An undeclared target
    /// register is auto-declared with the pointee type of the pointer.
    /// </remarks>
    /// <param name="viewfrom">The viewfrom instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for an auto-declared target local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="pointerPointeeTypes">The map from pointer variable name to its declared pointee <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    /// <exception cref="InvalidOperationException">Thrown when <c>string.get_Chars(int)</c> cannot be resolved via reflection.</exception>
    private void EmitViewfrom(
        ViewfromInstruction viewfrom,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> pointerPointeeTypes,
        PointerHandleType pointerHandleType)
    {
        UtopIRType pointeeType = pointerPointeeTypes[viewfrom.Pointer.Name];

        if (!locals.TryGetValue(viewfrom.Target.Name, out LocalBuilder? declaredLocal))
        {
            declaredLocal = ilGenerator.DeclareLocal(this.MapToClrType(pointeeType));
            cilGenerator.RegisterLocalName(declaredLocal, viewfrom.Target.Name);
            locals[viewfrom.Target.Name] = declaredLocal;
            localTypes[viewfrom.Target.Name] = pointeeType;
        }

        LocalBuilder handleLocal = locals[viewfrom.Pointer.Name];
        Type elementClrType = this.MapToClrType(pointeeType);

        Label yarnBranch = ilGenerator.DefineLabel();
        Label end = ilGenerator.DefineLabel();

        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Container);
        ilGenerator.Emit(OpCodes.Isinst, typeof(string));
        ilGenerator.Emit(OpCodes.Dup);
        ilGenerator.Emit(OpCodes.Brtrue, yarnBranch);
        ilGenerator.Emit(OpCodes.Pop);

        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Container);
        ilGenerator.Emit(OpCodes.Castclass, elementClrType.MakeArrayType());
        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Index);
        this.EmitArrayElementLoadOpcode(pointeeType, ilGenerator);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);
        ilGenerator.Emit(OpCodes.Br, end);

        ilGenerator.MarkLabel(yarnBranch);
        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Index);
        MethodInfo getCharsMethod = typeof(string).GetMethod("get_Chars", [typeof(int)])
            ?? throw new InvalidOperationException("'string.get_Chars(int)' could not be resolved.");
        ilGenerator.Emit(OpCodes.Callvirt, getCharsMethod);
        ilGenerator.Emit(OpCodes.Stloc, declaredLocal);

        ilGenerator.MarkLabel(end);
    }

    /// <summary>
    /// Emits CIL for a <see cref="ViewtoInstruction"/> by writing through the <c>PointerHandle</c> of
    /// the pointer into the array element it refers to, via the <c>stelem.*</c> opcode of the pointee
    /// type.
    /// </summary>
    /// <remarks>
    /// If the <c>Container</c> of the handle is a <c>string</c> instead of an array, an
    /// <see cref="InvalidOperationException"/> is thrown at runtime: a <c>yarn</c> is immutable, so
    /// writing through a pointer to one of its characters is a genuine runtime error, not an emitter
    /// limitation.
    /// </remarks>
    /// <param name="viewto">The viewto instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="pointerPointeeTypes">The map from pointer variable name to its declared pointee <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    /// <exception cref="InvalidOperationException">Thrown when the <c>string</c> constructor of <see cref="InvalidOperationException"/> cannot be resolved via reflection, or, at runtime, by the emitted IL, when the pointer refers into a <c>yarn</c>.</exception>
    private void EmitViewto(
        ViewtoInstruction viewto,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> pointerPointeeTypes,
        PointerHandleType pointerHandleType)
    {
        UtopIRType pointeeType = pointerPointeeTypes[viewto.Pointer.Name];
        LocalBuilder handleLocal = locals[viewto.Pointer.Name];

        Label arrayBranch = ilGenerator.DefineLabel();

        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Container);
        ilGenerator.Emit(OpCodes.Isinst, typeof(string));
        ilGenerator.Emit(OpCodes.Brfalse, arrayBranch);

        ConstructorInfo exceptionConstructor = typeof(InvalidOperationException).GetConstructor([typeof(string)])
            ?? throw new InvalidOperationException("'InvalidOperationException(string)' constructor could not be resolved.");
        ilGenerator.Emit(OpCodes.Ldstr, "Cannot write through a pointer to a yarn character; strings are immutable.");
        ilGenerator.Emit(OpCodes.Newobj, exceptionConstructor);
        ilGenerator.Emit(OpCodes.Throw);

        ilGenerator.MarkLabel(arrayBranch);
        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Container);
        ilGenerator.Emit(OpCodes.Castclass, this.MapToClrType(pointeeType).MakeArrayType());
        ilGenerator.Emit(OpCodes.Ldloca, handleLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Index);
        this.EmitStackLoadOperand(viewto.Value, ilGenerator, locals, parameterIndexes);
        this.EmitArrayElementStoreOpcode(pointeeType, ilGenerator);
    }

    /// <summary>
    /// Emits CIL for a <see cref="PointerArithmeticInstruction"/> by constructing a new
    /// <c>PointerHandle</c> with the same <c>Container</c> as the source pointer and an <c>Index</c>
    /// adjusted by the offset.
    /// </summary>
    /// <remarks>
    /// No unchecked address arithmetic is involved: only the <c>Index</c> field of the handle (a
    /// plain <see cref="int"/>) is adjusted. An undeclared target register is auto-declared as a
    /// <c>PointerHandle</c>.
    /// </remarks>
    /// <param name="pointerArithmetic">The pointer arithmetic instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="cilGenerator">The CIL generator to record the UtopIR name for an auto-declared target local.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="pointerPointeeTypes">The map from pointer variable name to its declared pointee <see cref="UtopIRType"/>.</param>
    /// <param name="pointerHandleType">The CLR members of the emitted <c>PointerHandle</c> value type.</param>
    private void EmitPointerArithmetic(
        PointerArithmeticInstruction pointerArithmetic,
        ILGenerator ilGenerator,
        CilGenerator cilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        Dictionary<string, UtopIRType> pointerPointeeTypes,
        PointerHandleType pointerHandleType)
    {
        UtopIRType pointeeType = pointerPointeeTypes[pointerArithmetic.Pointer.Name];

        if (!locals.TryGetValue(pointerArithmetic.Target.Name, out LocalBuilder? targetLocal))
        {
            targetLocal = ilGenerator.DeclareLocal(pointerHandleType.Type);
            cilGenerator.RegisterLocalName(targetLocal, pointerArithmetic.Target.Name);
            locals[pointerArithmetic.Target.Name] = targetLocal;
            localTypes[pointerArithmetic.Target.Name] = UtopIRType.Pointer;
        }

        pointerPointeeTypes[pointerArithmetic.Target.Name] = pointeeType;

        LocalBuilder sourceLocal = locals[pointerArithmetic.Pointer.Name];

        ilGenerator.Emit(OpCodes.Ldloca, targetLocal);
        ilGenerator.Emit(OpCodes.Ldloca, sourceLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Container);
        ilGenerator.Emit(OpCodes.Stfld, pointerHandleType.Container);

        ilGenerator.Emit(OpCodes.Ldloca, targetLocal);
        ilGenerator.Emit(OpCodes.Ldloca, sourceLocal);
        ilGenerator.Emit(OpCodes.Ldfld, pointerHandleType.Index);
        this.EmitStackLoadOperand(pointerArithmetic.Offset, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(pointerArithmetic.Operation == UtopIRPointerArithmeticOperation.Sum
            ? OpCodes.Add
            : OpCodes.Sub);

        ilGenerator.Emit(OpCodes.Stfld, pointerHandleType.Index);
    }

    /// <summary>
    /// Retrieves the <see cref="Label"/> for the given name, lazily calling
    /// <see cref="ILGenerator.DefineLabel"/> the first time the name is seen.
    /// </summary>
    /// <remarks>
    /// <c>sail</c>/<c>sailalike</c>/<c>sailunlike</c> can forward-reference a label not yet marked, which
    /// <see cref="ILGenerator"/> supports natively: a <see cref="Label"/> may be referenced before
    /// <see cref="ILGenerator.MarkLabel"/> is called on it.
    /// </remarks>
    /// <param name="name">The label name, without the <c>!</c> prefix.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="labels">The map from label name to <see cref="Label"/>.</param>
    /// <returns>The existing or newly-defined <see cref="Label"/> for <paramref name="name"/>.</returns>
    private Label GetOrDefineLabel(string name, ILGenerator ilGenerator, Dictionary<string, Label> labels)
    {
        if (!labels.TryGetValue(name, out Label label))
        {
            label = ilGenerator.DefineLabel();
            labels[name] = label;
        }

        return label;
    }

    /// <summary>
    /// Emits CIL for a <see cref="LabelInstruction"/> by marking the current position with its
    /// <see cref="Label"/>.
    /// </summary>
    /// <param name="labelInstruction">The label instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="labels">The map from label name to <see cref="Label"/>.</param>
    private void EmitLabel(LabelInstruction labelInstruction, ILGenerator ilGenerator, Dictionary<string, Label> labels)
    {
        ilGenerator.MarkLabel(this.GetOrDefineLabel(labelInstruction.Name.Name, ilGenerator, labels));
    }

    /// <summary>
    /// Emits CIL for a <see cref="SailInstruction"/> as an unconditional branch.
    /// </summary>
    /// <param name="sailInstruction">The sail instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="labels">The map from label name to <see cref="Label"/>.</param>
    private void EmitSail(SailInstruction sailInstruction, ILGenerator ilGenerator, Dictionary<string, Label> labels)
    {
        ilGenerator.Emit(OpCodes.Br, this.GetOrDefineLabel(sailInstruction.Label.Name, ilGenerator, labels));
    }

    /// <summary>
    /// Emits CIL for a <see cref="SailAlikeInstruction"/> as a branch taken when the <c>decree</c>
    /// value is <c>verity</c>.
    /// </summary>
    /// <param name="sailAlikeInstruction">The sailalike instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="labels">The map from label name to <see cref="Label"/>.</param>
    private void EmitSailAlike(
        SailAlikeInstruction sailAlikeInstruction,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, Label> labels)
    {
        this.EmitStackLoadOperand(sailAlikeInstruction.Value, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Brtrue, this.GetOrDefineLabel(sailAlikeInstruction.Label.Name, ilGenerator, labels));
    }

    /// <summary>
    /// Emits CIL for a <see cref="SailUnlikeInstruction"/> as a branch taken when the <c>decree</c>
    /// value is <c>nay</c>.
    /// </summary>
    /// <param name="sailUnlikeInstruction">The sailunlike instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="labels">The map from label name to <see cref="Label"/>.</param>
    private void EmitSailUnlike(
        SailUnlikeInstruction sailUnlikeInstruction,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, Label> labels)
    {
        this.EmitStackLoadOperand(sailUnlikeInstruction.Value, ilGenerator, locals, parameterIndexes);
        ilGenerator.Emit(OpCodes.Brfalse, this.GetOrDefineLabel(sailUnlikeInstruction.Label.Name, ilGenerator, labels));
    }

    /// <summary>
    /// Emits CIL for a <see cref="FindInstruction"/> loading the return value or 0 for a void return.
    /// </summary>
    /// <remarks>
    /// Where the function returns neither a 64-bit nor a floating-point type, such as the <c>int32</c> result of
    /// <c>Opera</c>, a 64-bit or floating-point value is narrowed via <c>conv.i4</c>, truncating it.  The type
    /// used to decide whether a conversion is needed is derived via <see cref="InferOperandType"/>
    /// for both a <see cref="VariableOperand"/> and a <see cref="LiteralOperand"/> alike, rather than
    /// switching on the operand CLR runtime type directly, so this stays correct automatically if a
    /// future <see cref="UtopIRType"/> is added to <see cref="Is64BitType"/> or <see cref="IsFloatType"/>.
    /// </remarks>
    /// <param name="find">The find instruction.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    /// <param name="localTypes">The map from variable name to <see cref="UtopIRType"/>.</param>
    /// <param name="returnType">The declared return type of the current function, or <c>null</c> if it is void.</param>
    private void EmitFind(
        FindInstruction find,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes,
        Dictionary<string, UtopIRType> localTypes,
        UtopIRTermType? returnType)
    {
        if (find.Value is null)
        {
            ilGenerator.Emit(OpCodes.Ldc_I4_0);
        }
        else
        {
            this.EmitStackLoadOperand(find.Value, ilGenerator, locals, parameterIndexes);
            UtopIRType valueType = this.InferOperandType(find.Value, localTypes);
            bool returnsWideValue = returnType is UtopIRTermType declared
                && (this.Is64BitType(declared.Type) || this.IsFloatType(declared.Type));
            if (!returnsWideValue && (this.Is64BitType(valueType) || this.IsFloatType(valueType)))
            {
                ilGenerator.Emit(OpCodes.Conv_I4);
            }
        }

        ilGenerator.Emit(OpCodes.Ret);
    }

    /// <summary>
    /// Loads a <see cref="UtopIROperand"/> onto the CIL evaluation stack.
    /// </summary>
    /// <remarks>
    /// For a <see cref="LiteralOperand"/>, the <c>ldc</c> opcode is inferred directly from the
    /// literal own CLR runtime type (see <see cref="EmitLoadLiteralValue"/>): the target
    /// register declared <see cref="UtopIRType"/> is not needed here.
    /// </remarks>
    /// <param name="operand">The operand to load.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    private void EmitStackLoadOperand(
        UtopIROperand operand,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes)
    {
        switch (operand)
        {
            case VariableOperand variableOperand:
                ilGenerator.Emit(OpCodes.Ldloc, locals[variableOperand.Variable.Name]);
                break;
            case ParameterOperand parameterOperand:
                ilGenerator.Emit(OpCodes.Ldarg, parameterIndexes[parameterOperand.Parameter.Name]);
                break;
            case LiteralOperand literalOperand:
                this.EmitLoadLiteralValue(literalOperand.Value, ilGenerator);
                break;
        }
    }

    /// <summary>
    /// Loads the value of a variable or parameter named by a bare string (rather than a
    /// <see cref="UtopIROperand"/>) onto the CIL evaluation stack, whether it is a declared local or a
    /// function parameter.
    /// </summary>
    /// <remarks>
    /// <see cref="VictimListInstruction.Array"/> and <see cref="AppointVictimInstruction.Array"/>
    /// reference the array by its bare name, not through the transformer distinction between
    /// <see cref="VariableOperand"/> and <see cref="ParameterOperand"/>, so this method checks both
    /// maps directly. Works for any type: an array-typed function parameter is already a CLR array
    /// reference, pushed with <c>ldarg</c> exactly like any other reference-typed parameter.
    /// </remarks>
    /// <param name="name">The variable or parameter name.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <param name="locals">The map from variable name to <see cref="LocalBuilder"/>.</param>
    /// <param name="parameterIndexes">The map from parameter name to its zero-based CLR argument index.</param>
    private void EmitLoadValueByName(
        string name,
        ILGenerator ilGenerator,
        Dictionary<string, LocalBuilder> locals,
        Dictionary<string, int> parameterIndexes)
    {
        if (locals.TryGetValue(name, out LocalBuilder? local))
        {
            ilGenerator.Emit(OpCodes.Ldloc, local);
        }
        else
        {
            ilGenerator.Emit(OpCodes.Ldarg, parameterIndexes[name]);
        }
    }

    /// <summary>
    /// Emits the appropriate <c>ldc</c> opcode for a compile-time literal value, inferring the
    /// opcode from the CLR type of the value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The CIL evaluation stack has no distinct unsigned <c>int32</c>/<c>int64</c> type: <c>ldc.i4</c>
    /// and <c>ldc.i8</c> simply push a raw 4-/8-byte bit pattern.  For <c>byte</c> and <c>ushort</c>,
    /// the <c>(int)</c> cast is a genuine zero-extending widen always producing a positive, correct
    /// value, e.g. <c>byte</c> <c>255</c> becomes <c>int</c> <c>255</c>.  For <c>uint</c> and
    /// <c>ulong</c>, the cast is a same-width bit-reinterpret, e.g. <c>uint</c> <c>4000000000</c>
    /// becomes the negative-looking <c>int</c> <c>-294967296</c>.  This looks alarming printed as a
    /// signed number, but the bit pattern is preserved exactly and is reinterpreted correctly once
    /// <c>stloc</c> stores it into a local declared with the true unsigned CLR type (see
    /// <see cref="MapToClrType"/>). The same bit-reinterpretation principle applies to
    /// <see cref="EmitArithmeticOpcode"/> for <c>div.un</c>/<c>rem.un</c>.
    /// </para>
    /// <para>
    /// <c>char</c> has no dedicated shape on the CIL evaluation stack, so it is loaded the same way
    /// as <c>byte</c> and <c>ushort</c>: its UTF-16 code unit is widened to <c>int32</c> via <c>ldc.i4</c>.
    /// </para>
    /// </remarks>
    /// <param name="value">The literal value to load.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="NotSupportedException">Thrown when the value CLR type is not supported in this version.</exception>
    private void EmitLoadLiteralValue(object value, ILGenerator ilGenerator)
    {
        switch (value)
        {
            case int int32:
                ilGenerator.Emit(OpCodes.Ldc_I4, int32);
                break;
            case long int64:
                ilGenerator.Emit(OpCodes.Ldc_I8, int64);
                break;
            case short int16:
                ilGenerator.Emit(OpCodes.Ldc_I4, (int)int16);
                break;
            case sbyte int8:
                ilGenerator.Emit(OpCodes.Ldc_I4, (int)int8);
                break;
            case uint uint32:
                ilGenerator.Emit(OpCodes.Ldc_I4, (int)uint32);
                break;
            case ulong uint64:
                ilGenerator.Emit(OpCodes.Ldc_I8, (long)uint64);
                break;
            case ushort uint16:
                ilGenerator.Emit(OpCodes.Ldc_I4, (int)uint16);
                break;
            case byte uint8:
                ilGenerator.Emit(OpCodes.Ldc_I4, (int)uint8);
                break;
            case double float64:
                ilGenerator.Emit(OpCodes.Ldc_R8, float64);
                break;
            case float float32:
                ilGenerator.Emit(OpCodes.Ldc_R4, float32);
                break;
            case char character:
                ilGenerator.Emit(OpCodes.Ldc_I4, (int)character);
                break;
            case bool boolean:
                ilGenerator.Emit(OpCodes.Ldc_I4, boolean ? 1 : 0);
                break;
            case string stringValue:
                ilGenerator.Emit(OpCodes.Ldstr, stringValue);
                break;
            case NaughtLiteral:
                ilGenerator.Emit(OpCodes.Ldnull);
                break;
            default:
                throw new NotSupportedException(
                    $"Literal value of CLR type '{value.GetType().Name}' is not supported by the CIL emitter in this version.");
        }
    }

    /// <summary>
    /// Emits the CIL arithmetic opcode corresponding to the given <see cref="UtopIRArithmeticOperation"/>.
    /// </summary>
    /// <remarks>
    /// Division and remainder use <c>div.un</c> and <c>rem.un</c> for unsigned types to preserve
    /// correct semantics.  All other operations use their signed equivalents which are bit-identical
    /// for two's-complement addition, subtraction and multiplication.
    /// </remarks>
    /// <param name="operation">The arithmetic operation.</param>
    /// <param name="type">The target variable type used to select signed vs unsigned division and remainder opcodes.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="InvalidOperationException">Thrown when called with <c>Max</c> or <c>Min</c> as those are handled separately via <see cref="EmitMaxMin"/>.</exception>
    private void EmitArithmeticOpcode(UtopIRArithmeticOperation operation, UtopIRType type, ILGenerator ilGenerator)
    {
        bool isUnsigned = this.IsUnsignedType(type);
        switch (operation)
        {
            case UtopIRArithmeticOperation.Sum or UtopIRArithmeticOperation.SumFloat:
                ilGenerator.Emit(OpCodes.Add);
                break;
            case UtopIRArithmeticOperation.Diff or UtopIRArithmeticOperation.DiffFloat:
                ilGenerator.Emit(OpCodes.Sub);
                break;
            case UtopIRArithmeticOperation.Prod or UtopIRArithmeticOperation.ProdFloat:
                ilGenerator.Emit(OpCodes.Mul);
                break;
            case UtopIRArithmeticOperation.Quot or UtopIRArithmeticOperation.QuotFloat:
                ilGenerator.Emit(isUnsigned
                    ? OpCodes.Div_Un
                    : OpCodes.Div);
                break;
            case UtopIRArithmeticOperation.Rem or UtopIRArithmeticOperation.RemFloat:
                ilGenerator.Emit(isUnsigned
                    ? OpCodes.Rem_Un
                    : OpCodes.Rem);
                break;
            case UtopIRArithmeticOperation.Max
                or UtopIRArithmeticOperation.Min
                or UtopIRArithmeticOperation.MaxFloat
                or UtopIRArithmeticOperation.MinFloat:
                throw new InvalidOperationException($"Operation '{operation}' must be handled by EmitMaxMin.");
            default:
                throw new InvalidOperationException($"Operation '{operation}' not supported.");
        }
    }

    /// <summary>
    /// Emits the CIL bitwise opcode corresponding to the given <see cref="UtopIRBitwiseOperation"/>.
    /// </summary>
    /// <remarks>
    /// The right shift uses <c>shr.un</c> for unsigned types so vacated high bits are zero-filled
    /// rather than sign-extended.  All other operations are bit-pattern identical for signed and
    /// unsigned types and use a single opcode.
    /// </remarks>
    /// <param name="operation">The bitwise operation.</param>
    /// <param name="type">The target variable type used to select the signed or unsigned right-shift opcode.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="operation"/> is not a recognised bitwise operation.</exception>
    private void EmitBitwiseOpcode(UtopIRBitwiseOperation operation, UtopIRType type, ILGenerator ilGenerator)
    {
        switch (operation)
        {
            case UtopIRBitwiseOperation.Chord:
                ilGenerator.Emit(OpCodes.And);
                break;
            case UtopIRBitwiseOperation.Harmony:
                ilGenerator.Emit(OpCodes.Or);
                break;
            case UtopIRBitwiseOperation.Discord:
                ilGenerator.Emit(OpCodes.Xor);
                break;
            case UtopIRBitwiseOperation.TransUp:
                ilGenerator.Emit(OpCodes.Shl);
                break;
            case UtopIRBitwiseOperation.TransDown:
                ilGenerator.Emit(this.IsUnsignedType(type)
                    ? OpCodes.Shr_Un
                    : OpCodes.Shr);
                break;
            default:
                throw new InvalidOperationException($"Operation '{operation}' not supported.");
        }
    }

    /// <summary>
    /// Emits the CIL comparison opcode(s) corresponding to the given <see cref="UtopIRComparisonOperation"/>.
    /// </summary>
    /// <remarks>
    /// * <c>alike</c> uses <c>ceq</c> directly, except on a <see cref="UtopIRType.Yarn"/> operand,
    ///   where <c>ceq</c> would compare string references rather than their contents: that case
    ///   calls <see cref="string.Equals(string, string)"/> instead.
    /// * <c>unlike</c> has no direct CIL opcode, so it is synthesised as the <c>alike</c> sequence
    ///   above followed by <c>ldc.i4.0</c>/<c>ceq</c> (the standard "not equal" idiom: negate an
    ///   equality result).
    /// * <c>preadam</c> and <c>lowerdeg</c> use <c>cgt</c> and <c>clt</c> respectively, selecting the unsigned variant for unsigned operand types for the same reason <see cref="EmitArithmeticOpcode"/> selects <c>div.un</c>/<c>rem.un</c>.
    /// </remarks>
    /// <param name="operation">The comparison operation.</param>
    /// <param name="operandType">The operand type used to select the signed or unsigned relational opcode.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="operation"/> is not a recognised comparison operation.</exception>
    private void EmitComparisonOpcode(UtopIRComparisonOperation operation, UtopIRType operandType, ILGenerator ilGenerator)
    {
        bool isUnsigned = this.IsUnsignedType(operandType);
        switch (operation)
        {
            case UtopIRComparisonOperation.Alike or UtopIRComparisonOperation.AlikeFloat:
                this.EmitAlikeOpcode(operandType, ilGenerator);
                break;
            case UtopIRComparisonOperation.Unlike or UtopIRComparisonOperation.UnlikeFloat:
                this.EmitAlikeOpcode(operandType, ilGenerator);
                ilGenerator.Emit(OpCodes.Ldc_I4_0);
                ilGenerator.Emit(OpCodes.Ceq);
                break;
            case UtopIRComparisonOperation.PreAdam or UtopIRComparisonOperation.PreAdamFloat:
                ilGenerator.Emit(isUnsigned
                    ? OpCodes.Cgt_Un
                    : OpCodes.Cgt);
                break;
            case UtopIRComparisonOperation.LowerDeg or UtopIRComparisonOperation.LowerDegFloat:
                ilGenerator.Emit(isUnsigned
                    ? OpCodes.Clt_Un
                    : OpCodes.Clt);
                break;
            default:
                throw new InvalidOperationException($"Operation '{operation}' not supported.");
        }
    }

    /// <summary>
    /// Emits the CIL sequence testing equality of the two values already on the evaluation stack,
    /// leaving a <c>bool</c> result.
    /// </summary>
    /// <remarks>
    /// A <see cref="UtopIRType.Yarn"/> operand calls <see cref="string.Equals(string, string)"/>
    /// instead of using <c>ceq</c>, since <c>ceq</c> on two string references compares identity, not
    /// content, and two equal strings are not guaranteed to be the same reference, for example, one
    /// read at runtime and one from a source-code literal.
    /// </remarks>
    /// <param name="operandType">The type of the two values on the stack.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    private void EmitAlikeOpcode(UtopIRType operandType, ILGenerator ilGenerator)
    {
        if (operandType == UtopIRType.Yarn)
        {
            ilGenerator.Emit(OpCodes.Call, typeof(string).GetMethod(nameof(string.Equals), [typeof(string), typeof(string)])!);
        }
        else
        {
            ilGenerator.Emit(OpCodes.Ceq);
        }
    }

    /// <summary>
    /// Emits the CIL <c>ldelem.*</c> opcode that loads an array element of the given
    /// <see cref="UtopIRType"/> onto the evaluation stack.
    /// </summary>
    /// <remarks>
    /// Unsigned narrow integer types (<see cref="UtopIRType.StandingPeer"/>,
    /// <see cref="UtopIRType.StandingPirate"/>, <see cref="UtopIRType.StandingSausageRoll"/>) and
    /// <see cref="UtopIRType.Stitch"/> (a 16-bit unsigned code unit) use the <c>u*</c>-suffixed opcode
    /// so the loaded value is zero-extended rather than sign-extended.  <see cref="UtopIRType.Yarn"/>
    /// is a CLR reference type and uses <c>ldelem.ref</c>.
    /// </remarks>
    /// <param name="elementType">The array declared element type.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="NotSupportedException">Thrown when <paramref name="elementType"/> has no supported array element opcode in this version.</exception>
    private void EmitArrayElementLoadOpcode(UtopIRType elementType, ILGenerator ilGenerator)
    {
        OpCode opcode = elementType switch
        {
            UtopIRType.Chancellor or UtopIRType.StandingChancellor => OpCodes.Ldelem_I8,
            UtopIRType.Peer => OpCodes.Ldelem_I4,
            UtopIRType.StandingPeer => OpCodes.Ldelem_U4,
            UtopIRType.Pirate => OpCodes.Ldelem_I2,
            UtopIRType.StandingPirate or UtopIRType.Stitch => OpCodes.Ldelem_U2,
            UtopIRType.SausageRoll => OpCodes.Ldelem_I1,
            UtopIRType.StandingSausageRoll or UtopIRType.Decree => OpCodes.Ldelem_U1,
            UtopIRType.Fathom => OpCodes.Ldelem_R8,
            UtopIRType.Foot => OpCodes.Ldelem_R4,
            UtopIRType.Yarn => OpCodes.Ldelem_Ref,
            _ => throw new NotSupportedException(
                $"UtopIR type '{elementType}' is not supported as an array element type by the CIL emitter in this version.")
        };

        ilGenerator.Emit(opcode);
    }

    /// <summary>
    /// Emits the CIL <c>stelem.*</c> opcode that stores a value from the evaluation stack into an
    /// array element of the given <see cref="UtopIRType"/>.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="EmitArrayElementLoadOpcode"/>, storing has no signed/unsigned distinction:
    /// a <c>stelem.*</c> opcode simply narrows and writes the bit pattern, so one opcode per width
    /// covers both a type and its unsigned counterpart. <see cref="UtopIRType.Yarn"/> is a CLR
    /// reference type and uses <c>stelem.ref</c>.
    /// </remarks>
    /// <param name="elementType">The array declared element type.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="NotSupportedException">Thrown when <paramref name="elementType"/> has no supported array element opcode in this version.</exception>
    private void EmitArrayElementStoreOpcode(UtopIRType elementType, ILGenerator ilGenerator)
    {
        OpCode opcode = elementType switch
        {
            UtopIRType.Chancellor or UtopIRType.StandingChancellor => OpCodes.Stelem_I8,
            UtopIRType.Peer or UtopIRType.StandingPeer => OpCodes.Stelem_I4,
            UtopIRType.Pirate or UtopIRType.StandingPirate or UtopIRType.Stitch => OpCodes.Stelem_I2,
            UtopIRType.SausageRoll or UtopIRType.StandingSausageRoll or UtopIRType.Decree => OpCodes.Stelem_I1,
            UtopIRType.Fathom => OpCodes.Stelem_R8,
            UtopIRType.Foot => OpCodes.Stelem_R4,
            UtopIRType.Yarn => OpCodes.Stelem_Ref,
            _ => throw new NotSupportedException(
                $"UtopIR type '{elementType}' is not supported as an array element type by the CIL emitter in this version.")
        };

        ilGenerator.Emit(opcode);
    }

    /// <summary>
    /// Emits the <c>conv.*</c> opcode that converts whatever is currently on the CIL evaluation stack
    /// to the given target type true CLR width and signedness.
    /// </summary>
    /// <remarks>
    /// Covers all integer and floating-point <see cref="UtopIRType"/> variants.  A single target-only
    /// conversion is sufficient regardless of the original type of the value.  <c>conv.*</c> opcodes
    /// convert whatever is on the stack so this also serves the <see cref="EmitWere"/> general
    /// widen/narrow cast between any pair of numeric types, not just the narrowing case
    /// <see cref="EmitMaxMin"/> uses.  Floating-point to integer conversion truncates toward zero,
    /// matching the Topsy Turvy runtime cast behaviour.  <see cref="UtopIRType.Stitch"/> uses
    /// <c>conv.u2</c>, the same opcode as <see cref="UtopIRType.StandingPirate"/> (<c>ushort</c>),
    /// since a .NET <c>char</c> is a 16-bit unsigned code unit on the CIL stack.
    /// </remarks>
    /// <param name="targetType">The UtopIR type to convert the top-of-stack value to.</param>
    /// <param name="ilGenerator">The IL generator for the current method body.</param>
    /// <exception cref="NotSupportedException">Thrown when <paramref name="targetType"/> has no supported conversion in this version.</exception>
    private void EmitConversion(UtopIRType targetType, ILGenerator ilGenerator)
    {
        OpCode opcode = targetType switch
        {
            UtopIRType.Chancellor => OpCodes.Conv_I8,
            UtopIRType.Peer => OpCodes.Conv_I4,
            UtopIRType.Pirate => OpCodes.Conv_I2,
            UtopIRType.SausageRoll => OpCodes.Conv_I1,
            UtopIRType.StandingChancellor => OpCodes.Conv_U8,
            UtopIRType.StandingPeer => OpCodes.Conv_U4,
            UtopIRType.StandingPirate => OpCodes.Conv_U2,
            UtopIRType.StandingSausageRoll => OpCodes.Conv_U1,
            UtopIRType.Fathom => OpCodes.Conv_R8,
            UtopIRType.Foot => OpCodes.Conv_R4,
            UtopIRType.Stitch => OpCodes.Conv_U2,
            _ => throw new NotSupportedException($"UtopIR type '{targetType}' is not supported by the CIL emitter conversion in this version.")
        };

        ilGenerator.Emit(opcode);
    }

    /// <summary>
    /// Determines if the <see cref="UtopIRType"/> is an unsigned integer type.
    /// </summary>
    /// <param name="type">The UtopIR type to test.</param>
    /// <returns><c>true</c> for unsigned integer types, otherwise <c>false</c>.</returns>
    private bool IsUnsignedType(UtopIRType type) =>
        type is UtopIRType.StandingChancellor
            or UtopIRType.StandingPeer
            or UtopIRType.StandingPirate
            or UtopIRType.StandingSausageRoll;

    /// <summary>
    /// Determines if the <see cref="UtopIRType"/> is a floating-point type.
    /// </summary>
    /// <param name="type">The UtopIR type to test.</param>
    /// <returns><c>true</c> for floating-point types, otherwise <c>false</c>.</returns>
    private bool IsFloatType(UtopIRType type) =>
        type is UtopIRType.Fathom
            or UtopIRType.Foot;

    /// <summary>
    /// Determines if the <see cref="UtopIRType"/> is an integer type of any width or signed-ness.
    /// </summary>
    /// <param name="type">The UtopIR type to test.</param>
    /// <returns><c>true</c> for integer types, otherwise <c>false</c>.</returns>
    private bool IsIntegerType(UtopIRType type) =>
        type is UtopIRType.Chancellor
            or UtopIRType.Peer
            or UtopIRType.Pirate
            or UtopIRType.SausageRoll
            or UtopIRType.StandingChancellor
            or UtopIRType.StandingPeer
            or UtopIRType.StandingPirate
            or UtopIRType.StandingSausageRoll;

    /// <summary>
    /// Determines if the <see cref="UtopIRType"/> is the <c>decree</c> (boolean) type.
    /// </summary>
    /// <param name="type">The UtopIR type to test.</param>
    /// <returns><c>true</c> for <see cref="UtopIRType.Decree"/>, otherwise <c>false</c>.</returns>
    private bool IsDecreeType(UtopIRType type) =>
        type is UtopIRType.Decree;

    /// <summary>
    /// Determines if the <see cref="UtopIRArithmeticOperation"/> is a floating-point operation.
    /// </summary>
    /// <param name="operation">The arithmetic operation to test.</param>
    /// <returns><c>true</c> for floating-point operations, otherwise <c>false</c>.</returns>
    private bool IsFloatOperation(UtopIRArithmeticOperation operation) =>
        operation is UtopIRArithmeticOperation.SumFloat
            or UtopIRArithmeticOperation.DiffFloat
            or UtopIRArithmeticOperation.ProdFloat
            or UtopIRArithmeticOperation.QuotFloat
            or UtopIRArithmeticOperation.RemFloat
            or UtopIRArithmeticOperation.MaxFloat
            or UtopIRArithmeticOperation.MinFloat;

    /// <summary>
    /// Determines if the <see cref="UtopIRType"/> is a 64-bit integer type.
    /// Returns <c>true</c> when the given <see cref="UtopIRType"/> occupies 64 bits on the CIL
    /// evaluation stack and therefore requires <c>conv.i4</c> before a <c>ret</c> from <c>Main</c>.
    /// </summary>
    /// <param name="type">The UtopIR type to test.</param>
    /// <remarks>
    /// 64-bit integer types occupy 64 bits on the CIL evaluation stack and therefore require
    /// conversion to 32-bit via the <c>conv.i4</c> IL opcode before returning from the <c>Main</c> method.
    /// </remarks>
    /// <returns><c>true</c> for 64-bit integer types, otherwise <c>false</c>.</returns>
    private bool Is64BitType(UtopIRType type) =>
        type is UtopIRType.Chancellor or UtopIRType.StandingChancellor;

    /// <summary>
    /// Maps a <see cref="UtopIRType"/> to the corresponding CLR <see cref="Type"/>.
    /// </summary>
    /// <param name="utopirType">The UtopIR type to map.</param>
    /// <returns>The CLR <see cref="Type"/>.</returns>
    /// <exception cref="NotSupportedException">Thrown when <paramref name="utopirType"/> has no supported CLR equivalent in this version.</exception>
    private Type MapToClrType(UtopIRType utopirType) => utopirType switch
    {
        UtopIRType.Chancellor => typeof(long),
        UtopIRType.Peer => typeof(int),
        UtopIRType.Pirate => typeof(short),
        UtopIRType.SausageRoll => typeof(sbyte),
        UtopIRType.StandingChancellor => typeof(ulong),
        UtopIRType.StandingPeer => typeof(uint),
        UtopIRType.StandingPirate => typeof(ushort),
        UtopIRType.StandingSausageRoll => typeof(byte),
        UtopIRType.Fathom => typeof(double),
        UtopIRType.Foot => typeof(float),
        UtopIRType.Stitch => typeof(char),
        UtopIRType.Decree => typeof(bool),
        UtopIRType.Yarn => typeof(string),
        _ => throw new NotSupportedException(
            $"UtopIR type '{utopirType}' is not supported by the CIL emitter in this version.")
    };

    /// <summary>
    /// Maps a <see cref="UtopIRTermType"/>, valid in a <c>term</c>/<c>finds</c> signature position, to
    /// the corresponding CLR <see cref="Type"/>.
    /// </summary>
    /// <remarks>
    /// For the array form, where <see cref="UtopIRTermType.Type"/> is <see cref="UtopIRType.Array"/>,
    /// the result is the CLR array type of the mapped element type, for example <c>list.peer</c>
    /// becomes <c>int[]</c>. A CLR array is already a reference type, so a
    /// <c>list.&lt;type&gt;</c> parameter or return value needs no special handling elsewhere in this
    /// emitter.
    /// </remarks>
    /// <param name="type">The term type to map.</param>
    /// <returns>The corresponding CLR <see cref="Type"/>.</returns>
    private Type MapTermTypeToClrType(UtopIRTermType type) =>
        type.Type == UtopIRType.Array
            ? this.MapToClrType(type.ElementType!.Value).MakeArrayType()
            : this.MapToClrType(type.Type);

    /// <summary>
    /// Maps a CLR <see cref="Type"/> to the corresponding <see cref="UtopIRType"/>, the reverse of
    /// <see cref="MapToClrType"/>.
    /// </summary>
    /// <remarks>
    /// Used to record a <see cref="CilExternalFunction.ReturnType"/> in <c>localTypes</c> when
    /// auto-declaring a <c>summon.find</c> result register: the descriptor only
    /// carries a CLR <see cref="Type"/>, but every other target register in this
    /// emitter is tracked by its <see cref="UtopIRType"/>.
    /// </remarks>
    /// <param name="clrType">The CLR type to map.</param>
    /// <returns>The corresponding <see cref="UtopIRType"/>.</returns>
    /// <exception cref="NotSupportedException">Thrown when <paramref name="clrType"/> has no corresponding <see cref="UtopIRType"/> in this version.</exception>
    private UtopIRType MapClrTypeToUtopIRType(Type clrType)
    {
        if (clrType == typeof(long)) return UtopIRType.Chancellor;
        if (clrType == typeof(int)) return UtopIRType.Peer;
        if (clrType == typeof(short)) return UtopIRType.Pirate;
        if (clrType == typeof(sbyte)) return UtopIRType.SausageRoll;
        if (clrType == typeof(ulong)) return UtopIRType.StandingChancellor;
        if (clrType == typeof(uint)) return UtopIRType.StandingPeer;
        if (clrType == typeof(ushort)) return UtopIRType.StandingPirate;
        if (clrType == typeof(byte)) return UtopIRType.StandingSausageRoll;
        if (clrType == typeof(double)) return UtopIRType.Fathom;
        if (clrType == typeof(float)) return UtopIRType.Foot;
        if (clrType == typeof(char)) return UtopIRType.Stitch;
        if (clrType == typeof(bool)) return UtopIRType.Decree;
        if (clrType == typeof(string)) return UtopIRType.Yarn;

        throw new NotSupportedException(
            $"External function CLR return type '{clrType.Name}' has no corresponding UtopIR type in this version.");
    }

    /// <summary>
    /// Infers the <see cref="UtopIRType"/> of a <see cref="UtopIROperand"/> used to declare a CIL
    /// local for a UtopIR temporary register that was never given an explicit
    /// <see cref="WelcomeInstruction"/> (please see the remarks on <see cref="EmitArithmetic"/>).
    /// </summary>
    /// <param name="operand">The operand to infer a type for.</param>
    /// <param name="localTypes">The map from variable name to its already-known <see cref="UtopIRType"/>.</param>
    /// <returns>
    /// For a <see cref="VariableOperand"/>, the already-recorded type of the referenced variable.
    /// For a <see cref="LiteralOperand"/>, the type inferred from the literal own CLR runtime type
    /// (the reverse of <see cref="MapToClrType"/>).
    /// </returns>
    /// <exception cref="NotSupportedException">Thrown when a <see cref="LiteralOperand"/> CLR runtime type has no corresponding <see cref="UtopIRType"/> in this version.</exception>
    private UtopIRType InferOperandType(UtopIROperand operand, Dictionary<string, UtopIRType> localTypes) => operand switch
    {
        VariableOperand variableOperand => localTypes[variableOperand.Variable.Name],
        ParameterOperand parameterOperand => localTypes[parameterOperand.Parameter.Name],
        LiteralOperand literalOperand => literalOperand.Value switch
        {
            long => UtopIRType.Chancellor,
            int => UtopIRType.Peer,
            short => UtopIRType.Pirate,
            sbyte => UtopIRType.SausageRoll,
            ulong => UtopIRType.StandingChancellor,
            uint => UtopIRType.StandingPeer,
            ushort => UtopIRType.StandingPirate,
            byte => UtopIRType.StandingSausageRoll,
            double => UtopIRType.Fathom,
            float => UtopIRType.Foot,
            char => UtopIRType.Stitch,
            bool => UtopIRType.Decree,
            string => UtopIRType.Yarn,
            _ => throw new NotSupportedException(
                $"Literal value of CLR type '{literalOperand.Value.GetType().Name}' has no corresponding UtopIR type in this version.")
        },
        _ => throw new NotSupportedException($"Operand type '{operand.GetType().Name}' is not supported.")
    };
}
