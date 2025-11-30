using System;

namespace PySharp.Attributes;

/// <summary>
/// Maps a C# method on an interface to a concrete Python function.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class PyMethodAttribute : Attribute
{
    public PyMethodAttribute(string pythonMethodName)
    {
        if (string.IsNullOrWhiteSpace(pythonMethodName))
        {
            throw new ArgumentException("Python method name cannot be null or whitespace.", nameof(pythonMethodName));
        }

        PythonMethodName = pythonMethodName.Trim();
    }

    public string PythonMethodName { get; }
}

