using System;

namespace PySharp.Attributes;

/// <summary>
/// Declares which Python class and module should back a C# interface.
/// </summary>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false, Inherited = true)]
public sealed class PyClassAttribute : Attribute
{
    public PyClassAttribute(string pythonClassName, string? moduleName = null)
    {
        if (string.IsNullOrWhiteSpace(pythonClassName))
        {
            throw new ArgumentException("Python class name cannot be null or whitespace.", nameof(pythonClassName));
        }

        PythonClassName = pythonClassName.Trim();
        ModuleName = string.IsNullOrWhiteSpace(moduleName)
            ? PythonClassName
            : moduleName.Trim();
    }

    /// <summary>
    /// Name of the Python module (file) to import.
    /// Defaults to the class name when not provided.
    /// </summary>
    public string ModuleName { get; }

    /// <summary>
    /// Name of the Python class to instantiate inside the module.
    /// </summary>
    public string PythonClassName { get; }
}

