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
    // The one Application a process can have: the program's own, with the resources of App.xaml (the
    // UI library's themes, tokens, fonts, styles, strings) but never started, so no window opens.
    // Set before anything reads it: the program under test keeps its settings in a folder of this run.
    static Host()
    {
        var folder = Path.Combine(Path.GetTempPath(), "maba-gui-tests-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        Environment.SetEnvironmentVariable("MABA_SETTINGS_DIR", folder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        };
    }

    // Touching the class runs the lines above.
    public static void Prepare() { }

    // True once the program's own start-up has run in this process (it never should).
    public static bool Started => System.Windows.Application.Current?.Windows.OfType<Maba.Gui.Views.MainWindow>().Any(w => w.DataContext != null && w.IsLoaded) == true;

    public static System.Windows.Application App()
    {
        if (System.Windows.Application.Current is { } current) return current;
        var app = new Maba.Gui.App();
        app.InitializeComponent();
        // A test may build the main window and close it; that must not end the application object.
        app.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
        RefuseStartup(app);
        return app;
    }

    private sealed class StartupRefused : Exception { }

    // WPF queues the program's start-up (settings, main window, update check) when the Application
    // object is made and runs it the first time queued work is let through. The tests want the object,
    // not the program, so the start-up is used up here: it raises Startup before anything else, and
    // stopping it there keeps the rest from running.
    private static void RefuseStartup(System.Windows.Application app)
    {
        void Refuse(object sender, System.Windows.StartupEventArgs e) => throw new StartupRefused();
        void Swallow(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            if (e.Exception is StartupRefused) e.Handled = true;
        }
        app.Startup += Refuse;
        app.DispatcherUnhandledException += Swallow;
        Look.Settle();
        app.Startup -= Refuse;
        app.DispatcherUnhandledException -= Swallow;
    }
}

public static class Program
{
    // Runs every test whose name, written Class.Method, contains args[0] (all without it). Exit 1 when one failed or the
    // filter matched nothing.
    [STAThread]
    public static int Main(string[] args)
    {
        Host.Prepare();
        var filter = args.Length > 0 ? args[0] : "";
        var tests = typeof(Program).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<TestCaseAttribute>() != null && (m.DeclaringType!.Name + "." + m.Name).Contains(filter, StringComparison.Ordinal))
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
