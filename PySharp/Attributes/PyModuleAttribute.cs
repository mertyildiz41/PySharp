using System;

namespace PySharp.Attributes;

/// <summary>
/// Marks an interface as a direct module accessor.
/// Methods can call functions or class methods directly on the module.
/// </summary>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false, Inherited = true)]
public sealed class PyModuleAttribute : Attribute
{
    public PyModuleAttribute(string moduleName)
    {
        if (string.IsNullOrWhiteSpace(moduleName))
        {
            throw new ArgumentException("Module name cannot be null or whitespace.", nameof(moduleName));
        }
        ModuleName = moduleName.Trim();
    }

    public string ModuleName { get; }
}

