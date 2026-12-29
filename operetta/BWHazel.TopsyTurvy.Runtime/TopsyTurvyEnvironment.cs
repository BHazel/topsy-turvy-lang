using System.Collections.Generic;
using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.Runtime;

/// <summary>
/// Manages variable storage and scoping for a Topsy Turvy execution context.
/// </summary>
/// <remarks>
/// <para>
/// The environment is a hierarchical structure that enables variable scoping at runtime.  Each environment defines a scope for
/// variable declarations and each can have an optional enclosing environment.  The global environment is the top-level environment
/// that exists for the lifetime of a programme.  Variables can only be declared in the current environment but access and assignment
/// can be performed in the current environment or any enclosing environment.  Function environments are isolated and have no
/// enclosing environment to ensure variables declared outside of a function are not visible inside the function and variables
/// declared inside a function are not visible outside of the function.
/// </para>
/// <para>
/// The following example demonstrates creating environments and working with variables.
/// </para>
/// <code>
/// // Create the global environment and declare a variable in it.
/// TopsyTurvyEnvironment globalEnvironment = TopsyTurvyEnvironment.CreateGlobal();
/// globalEnvironment.Declare("LovesickMaidens", TopsyTurvyValue.Integer(20));
/// 
/// // Create a nested environment, declare and assign a variable in it and get a variable in the enclosing environment.
/// TopsyTurvyEnvironment nestedEnvironment = globalEnvironment.CreateNested();
/// nestedEnvironment.Declare("PoemTopic", TopsyTurvyValue.String("Churn"));
/// nestedEnvironment.Assign("PoemTopic", TopsyTurvyValue.String("Hollow"));
/// TopsyTurvyValue lovesickMaidens = nestedEnvironment.Get("LovesickMaidens");
/// 
/// // Create a function environment and declare a variable in it.
/// TopsyTurvyEnvironment functionEnvironment = TopsyTurvyEnvironment.CreateFunctionEnvironment();
/// functionEnvironment.Declare("TotalLords", TopsyTurvyValue.Integer(15));
/// </code>
/// </remarks>
public sealed class TopsyTurvyEnvironment
{
    private readonly Dictionary<string, TopsyTurvyValue> variables = [];
    private readonly HashSet<string> constants = [];
    private readonly TopsyTurvyEnvironment? enclosingEnvironment;

    /// <summary>
    /// Initialises a new instance of the <see cref="TopsyTurvyEnvironment"/> class with an optional enclosing environment.
    /// </summary>
    /// <param name="enclosing">The optional enclosing environment.</param>
    private TopsyTurvyEnvironment(TopsyTurvyEnvironment? enclosing)
    {
        this.enclosingEnvironment = enclosing;
    }

    /// <summary>
    /// Creates a new top-level global environment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The global environment is the top-level environment that exists for the lifetime of a running programme and has no enclosing
    /// environment.
    /// </para>
    /// <code>
    /// TopsyTurvyEnvironment globalEnvironment = TopsyTurvyEnvironment.CreateGlobal();
    /// </code>
    /// </remarks>
    public static TopsyTurvyEnvironment CreateGlobal() => new(null);

    /// <summary>
    /// Creates a nested environment whose enclosing chain includes this environment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Variables declared in the nested environment are not visible in the enclosing
    /// environment.  Variables in the enclosing environment remain readable and assignable
    /// from the nested environment.
    /// </para>
    /// <code>
    /// TopsyTurvyEnvironment globalEnvironment = TopsyTurvyEnvironment.CreateGlobal();
    /// TopsyTurvyEnvironment nestedEnvironment = globalEnvironment.CreateNested();
    /// </code>
    /// </remarks>
    public TopsyTurvyEnvironment CreateNested() => new(this);

    /// <summary>
    /// Creates an isolated environment for a function call, with no enclosing chain.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Function environments are isolated from the enclosing environment chain to ensure that variables declared in a function
    /// are not visible outside of the function.  The enclosing environment is set to <c>null</c> to prevent access to variables
    /// in the calling environment.
    /// </para>
    /// <para>
    /// It should be noted that the environment created by this method is identical to a global environment, but is not
    /// the same instance as the global environment.  Both methods exist to provide clear intent when creating environments.
    /// </para>
    /// <code>
    /// TopsyTurvyEnvironment functionEnvironment = TopsyTurvyEnvironment.CreateFunctionEnvironment();
    /// </code>
    /// </remarks>
    public static TopsyTurvyEnvironment CreateFunctionEnvironment() => new(null);

    /// <summary>
    /// Declares a new variable in this environment with the given initial value and optional constant constraint.
    /// </summary>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The initial value.</param>
    /// <param name="isConstant">When <c>true</c> the variable is a constant and may not be reassigned.</param>
    /// <remarks>
    /// <para>
    /// Variables can only be declared in the current environment instance.  When <paramref name="isConstant"/> is <c>true</c>,
    /// any subsequent call to <see cref="Assign"/> for the same name will throw a <see cref="TopsyTurvyRuntimeException"/>.
    /// </para>
    /// <code>
    /// TopsyTurvyEnvironment environment = TopsyTurvyEnvironment.CreateGlobal();
    /// environment.Declare("LovesickMaidens", TopsyTurvyValue.Integer(20), isConstant: true);
    /// </code>
    /// </remarks>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown if <paramref name="name"/> is already declared in this environment.</exception>
    public void Declare(string name, TopsyTurvyValue value, bool isConstant = false)
    {
        if (this.variables.ContainsKey(name))
        {
            throw new TopsyTurvyRuntimeException($"Variable '{name}' is already declared in this scope.");
        }

        this.variables[name] = value;
        if (isConstant)
        {
            this.constants.Add(name);
        }
    }

    /// <summary>
    /// Returns a read-only view of all variables declared directly in this environment.
    /// </summary>
    /// <remarks>
    /// Only the immediate scope is returned and the enclosing chain is not walked.
    /// </remarks>
    /// <returns>A <see cref="IReadOnlyDictionary{TKey,TValue}"/> mapping each variable name to its current value.</returns>
    public IReadOnlyDictionary<string, TopsyTurvyValue> GetVariables() =>
        this.variables;

    /// <summary>
    /// Gets the enclosing environment in the scope chain, or <c>null</c> if this environment has none.
    /// </summary>
    /// <remarks>
    /// Returns <c>null</c> for both the global environment and any function environment, since a function
    /// environment is deliberately isolated with no enclosing chain (see <see cref="CreateFunctionEnvironment"/>).
    /// An example use for this property is to walk the enclosing chain to build a full picture of all variables
    /// in-scope for a paused frame in a debugger.
    /// </remarks>
    public TopsyTurvyEnvironment? Enclosing => this.enclosingEnvironment;

    /// <summary>
    /// Determines whether a variable is declared as a constant in this environment.
    /// </summary>
    /// <param name="name">The variable name.</param>
    /// <returns><c>true</c> if the variable was declared with the <c>CONSERVATIVE</c> modifier, otherwise <c>false</c>.</returns>
    /// <remarks>
    /// Only the current environment is checked.  This method does not walk the enclosing chain.
    /// Use this before a mutation operation to provide a clear error when targeting a constant declared in this scope.
    /// </remarks>
    public bool IsConstant(string name) => this.constants.Contains(name);

    /// <summary>
    /// Determines whether a variable is declared as a constant anywhere in the accessible scope chain.
    /// </summary>
    /// <param name="name">The variable name.</param>
    /// <returns><c>true</c> if the variable was declared with the <c>CONSERVATIVE</c> modifier in any accessible scope, otherwise <c>false</c>.</returns>
    /// <remarks>
    /// Walks the enclosing chain to find the scope where the variable is declared, then checks whether it is constant there.
    /// Use this when the variable may have been declared in an enclosing scope, such as when mutating an array element inside a conditional block.
    /// </remarks>
    public bool IsConstantInChain(string name)
    {
        if (this.variables.ContainsKey(name))
        {
            return this.constants.Contains(name);
        }

        return this.enclosingEnvironment?.IsConstantInChain(name) ?? false;
    }

    /// <summary>
    /// Assigns a new value to an existing variable, walking the enclosing chain to find it.
    /// </summary>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The new value.</param>
    /// <remarks>
    /// <para>
    /// The new value is converted to the type of the value being replaced, so that a variable keeps its declared type.
    /// Variables can be assigned in the current environment or any enclosing environment.  If the variable is not found in the current environment,
    /// the enclosing chain is walked until the variable is found or the chain ends.
    /// </para>
    /// <code>
    /// TopsyTurvyEnvironment globalEnvironment = TopsyTurvyEnvironment.CreateGlobal();
    /// globalEnvironment.Declare("LovesickMaidens", TopsyTurvyValue.Integer(20));
    /// globalEnvironment.Assign("LovesickMaidens", TopsyTurvyValue.Integer(30));
    /// </code>
    /// </remarks>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown if <paramref name="name"/> has not been declared in any accessible environment.</exception>
    public void Assign(string name, TopsyTurvyValue value)
    {
        if (this.variables.ContainsKey(name))
        {
            if (this.constants.Contains(name))
            {
                throw new TopsyTurvyRuntimeException($"'{name}' is CONSERVATIVE: it has been appointed and cannot be reassigned.");
            }

            this.variables[name] = value.ConvertTo(this.variables[name].Type);
            return;
        }

        if (this.enclosingEnvironment != null)
        {
            this.enclosingEnvironment.Assign(name, value);
            return;
        }

        throw new TopsyTurvyRuntimeException($"Variable '{name}' has not been declared.");
    }

    /// <summary>
    /// Retrieves the value of a variable, walking the enclosing chain to find it.
    /// </summary>
    /// <param name="name">The variable name.</param>
    /// <returns>The current value of the variable.</returns>
    /// <remarks>
    /// <para>
    /// Variables can be retrieved from the current environment or any enclosing environment.  If the variable is not found in the
    /// current environment, the enclosing chain is walked until the variable is found or the chain ends.
    /// </para>
    /// <code>
    /// TopsyTurvyEnvironment globalEnvironment = TopsyTurvyEnvironment.CreateGlobal();
    /// globalEnvironment.Declare("LovesickMaidens", TopsyTurvyValue.Integer(20));
    /// TopsyTurvyValue value = globalEnvironment.Get("LovesickMaidens");
    /// </code>
    /// </remarks>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown if <paramref name="name"/> has not been declared in any accessible environment.</exception>
    public TopsyTurvyValue Get(string name)
    {
        if (this.variables.TryGetValue(name, out TopsyTurvyValue? value))
        {
            return value;
        }

        if (this.enclosingEnvironment != null)
        {
            return this.enclosingEnvironment.Get(name);
        }

        throw new TopsyTurvyRuntimeException($"Variable '{name}' has not been declared.");
    }
}
