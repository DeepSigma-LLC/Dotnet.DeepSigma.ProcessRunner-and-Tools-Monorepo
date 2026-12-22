using DeepSigma.ProcessRunner;
using System.Reflection;
using Xunit;

namespace DeepSigma.TestSupport;

/// <summary>
/// Convention checks every tool package's tests run, so a new tool class or command
/// cannot be added without declaring the tool it needs (see <see cref="TerminalCommand.Tool"/>).
/// </summary>
/// <remarks>
/// <para>
/// WHY THIS IS A TEST AND NOT A COMPILER-ENFORCED CONTRACT.
/// Every tool command must carry a <see cref="ToolInfo"/>, so a missing tool fails with
/// <c>ToolNotFoundException</c> and install instructions instead of a bare start failure (or, for
/// Windows batch shims like npm, a confusing exit code). The natural way to require that is an
/// interface such as <c>interface ITool { static abstract ToolInfo Tool { get; } }</c>. But tool
/// classes are <c>static</c> (Git, Python, Npm, ...), and C# does not let static classes implement
/// interfaces (error CS0714), even with static abstract members (C# 11+). The alternatives were worse:
/// turning every tool class into a sealed class with a private constructor only to carry an interface
/// (which still would not prove each command sets <see cref="TerminalCommand.Tool"/>), making
/// <c>Tool</c> required on every command (which breaks Shell.Run and TerminalCommand.Raw, which rightly
/// have none), or writing a Roslyn analyzer (too much machinery for one rule).
/// </para>
/// <para>
/// REVISIT: if C# ever lets static classes implement interfaces (or adds an equivalent, such as
/// static-class constraints or "shapes"), replace the property check here with that interface so the
/// compiler enforces it. The per-command check (every method returns a command with Tool set) would
/// still be worth keeping, since an interface can only require the property, not its use.
/// </para>
/// <para>
/// LIMITATION: this only protects packages whose test project calls it. Every tool package's test
/// project needs a one-line convention test, e.g.
/// <c>ToolConventions.AssertEveryCommandDeclaresATool(typeof(Git).Assembly)</c>.
/// </para>
/// </remarks>
internal static class ToolConventions
{
    /// <summary>
    /// Checks every public type in <paramref name="assembly"/> that builds commands (has a public method
    /// returning <see cref="TerminalCommand"/>):
    /// <list type="number">
    /// <item>it exposes a public <c>Tool</c> property of type <see cref="ToolInfo"/>, and</item>
    /// <item>every such method, called with placeholder arguments, returns a command with <see cref="TerminalCommand.Tool"/> set.</item>
    /// </list>
    /// </summary>
    /// <param name="assembly">The tool package's assembly.</param>
    /// <param name="instances">One instance of each non-static type that builds commands (e.g. a PythonEnvironment).</param>
    public static void AssertEveryCommandDeclaresATool(Assembly assembly, params object[] instances) =>
        AssertEveryCommandDeclaresATool(assembly.GetExportedTypes(), instances);

    /// <inheritdoc cref="AssertEveryCommandDeclaresATool(Assembly, object[])"/>
    /// <param name="types">The types to check.</param>
    /// <param name="instances">One instance of each non-static type that builds commands.</param>
    public static void AssertEveryCommandDeclaresATool(IEnumerable<Type> types, params object[] instances)
    {
        List<string> violations = [];
        int commandsChecked = 0;

        foreach (Type type in types)
        {
            var builders = type
                .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.ReturnType == typeof(TerminalCommand) && !m.IsSpecialName)
                .ToList();
            if (builders.Count == 0)
                continue;

            var toolProperty = type.GetProperty("Tool", BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
            if (toolProperty?.PropertyType != typeof(ToolInfo))
                violations.Add($"{type.Name}: builds commands but has no public 'Tool' property of type {nameof(ToolInfo)}.");

            object? instance = null;
            if (builders.Any(m => !m.IsStatic))
            {
                instance = instances.FirstOrDefault(type.IsInstanceOfType);
                if (instance is null)
                {
                    violations.Add($"{type.Name}: has instance command methods; pass an instance of it to {nameof(AssertEveryCommandDeclaresATool)}.");
                    continue;
                }
            }

            foreach (MethodInfo method in builders)
            {
                string name = $"{type.Name}.{method.Name}({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name))})";

                object?[] arguments;
                try
                {
                    arguments = [.. method.GetParameters().Select(Placeholder)];
                }
                catch (NotSupportedException ex)
                {
                    violations.Add($"{name}: {ex.Message}");
                    continue;
                }

                TerminalCommand command;
                try
                {
                    command = (TerminalCommand)method.Invoke(method.IsStatic ? null : instance, arguments)!;
                }
                catch (TargetInvocationException ex)
                {
                    violations.Add($"{name}: threw {ex.InnerException?.GetType().Name} with placeholder arguments: {ex.InnerException?.Message}");
                    continue;
                }

                commandsChecked++;
                if (command.Tool is null)
                    violations.Add($"{name}: returns a command without a Tool.");
            }
        }

        if (commandsChecked == 0 && violations.Count == 0)
            violations.Add("No public methods returning TerminalCommand were found. Is this the right assembly?");

        if (violations.Count > 0)
            Assert.Fail("Tool convention violations:\n  " + string.Join("\n  ", violations));
    }

    private static object? Placeholder(ParameterInfo parameter)
    {
        Type type = parameter.ParameterType;
        if (type == typeof(string)) return "placeholder";
        if (type == typeof(string[])) return new[] { "placeholder" };
        if (type == typeof(IEnumerable<string>)) return new[] { "placeholder" };
        if (type == typeof(int)) return 1;
        if (type == typeof(bool)) return false;
        if (type == typeof(TimeSpan)) return TimeSpan.FromSeconds(1);
        if (parameter.HasDefaultValue) return parameter.DefaultValue;

        // Options records and classes (e.g. SearchOptions): build one through its simplest public constructor.
        if (type.IsClass && type.GetConstructors().OrderBy(c => c.GetParameters().Length).FirstOrDefault() is { } constructor)
            return constructor.Invoke([.. constructor.GetParameters().Select(Placeholder)]);

        throw new NotSupportedException(
            $"no placeholder for parameter '{parameter.Name}' of type {type.Name}; add one to {nameof(ToolConventions)}.{nameof(Placeholder)}.");
    }
}
