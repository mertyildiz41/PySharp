using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PySharp.Core;
using PySharp.Examples;

namespace PySharp;

internal static class Program
{
    public static async Task Main()
    {
        var pythonPaths = ResolvePythonSearchPaths().ToArray();
        if (pythonPaths.Length == 0)
        {
            throw new InvalidOperationException(
                "Unable to locate the 'python' folder. Please ensure it exists or set PYSHARP_PYTHON_PATH.");
        }

        PythonEngineInitializer.Initialize(extraPaths: pythonPaths);

        var mathOps = PyWrapperFactory.Create<IMathOps>();

        Console.WriteLine($"3 + 5 = {mathOps.Add(3, 5)}");
        Console.WriteLine($"2 * 4 = {mathOps.Multiply(2, 4)}");
        Console.WriteLine($"6 * 7 (async) = {await mathOps.MultiplyAsync(6, 7)}");
    }

    private static IEnumerable<string> ResolvePythonSearchPaths()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "python"),
            // From bin/Debug/net9.0 -> ../../../../python (solution root)
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "python"),
            Environment.GetEnvironmentVariable("PYSHARP_PYTHON_PATH")
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var fullPath = Path.GetFullPath(candidate);
            if (Directory.Exists(fullPath))
            {
                yield return fullPath;
            }
        }
    }
}
