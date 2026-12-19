// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Maba.Gui.Tests;

// Marks a public static void method as a test.
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestCaseAttribute : Attribute
{
}

public static class T
{
    internal static readonly List<string> Failures = new();

    // Records the place and the text of a condition that does not hold; the test goes on.
    public static void Check(bool condition,
                             [CallerArgumentExpression(nameof(condition))] string expression = "",
                             [CallerFilePath] string file = "",
                             [CallerLineNumber] int line = 0)
    {
        if (!condition) Failures.Add($"{Path.GetFileName(file)}:{line}  {expression}");
    }
}

public static class Host
{
    // Resource dictionaries and pack URIs need the one Application a process can have.
    public static System.Windows.Application App() => System.Windows.Application.Current ?? new System.Windows.Application();
}

public static class Program
{
    // Runs every test whose name contains args[0] (all without it). Exit 1 when one failed or the
    // filter matched nothing.
    [STAThread]
    public static int Main(string[] args)
    {
        var filter = args.Length > 0 ? args[0] : "";
        var tests = typeof(Program).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestCaseAttribute>() != null && m.Name.Contains(filter, StringComparison.Ordinal))
            .OrderBy(m => m.DeclaringType!.Name, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToList();
        var failed = 0;
        foreach (var test in tests)
        {
            T.Failures.Clear();
            try
            {
                test.Invoke(null, null);
            }
            catch (TargetInvocationException e)
            {
                var cause = e.InnerException ?? e;
                T.Failures.Add($"{cause.GetType().Name}: {cause.Message}");
            }
            if (T.Failures.Count == 0) continue;
            failed++;
            foreach (var failure in T.Failures) Console.WriteLine($"FAIL {failure}");
            Console.WriteLine($"  in {test.DeclaringType!.Name}.{test.Name}");
        }
        Console.WriteLine($"{tests.Count} tests, {failed} failed");
        if (tests.Count == 0) Console.WriteLine($"no test name contains \"{filter}\"");
        return failed == 0 && tests.Count > 0 ? 0 : 1;
    }
}
