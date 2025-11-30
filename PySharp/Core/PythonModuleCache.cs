using System;
using System.Collections.Concurrent;
using Python.Runtime;

namespace PySharp.Core;

/// <summary>
/// Provides a thread-safe cache of imported Python modules to avoid repeated imports.
/// </summary>
internal static class PythonModuleCache
{
    private static readonly ConcurrentDictionary<string, PyObject> Cache = new(StringComparer.Ordinal);

    public static PyObject GetModule(string moduleName)
    {
        if (string.IsNullOrWhiteSpace(moduleName))
        {
            throw new ArgumentException("Module name cannot be null or whitespace.", nameof(moduleName));
        }

        return Cache.GetOrAdd(moduleName, static name =>
        {
            using var gil = Py.GIL();
            try
            {
                // Import and keep a reference - pythonnet 3.x manages ref counting automatically
                return Py.Import(name);
            }
            catch (PythonException ex)
            {
                throw new InvalidOperationException(
                    $"Failed to import Python module '{name}'. Ensure '{name}.py' is discoverable on sys.path.",
                    ex);
            }
        });
    }
}

