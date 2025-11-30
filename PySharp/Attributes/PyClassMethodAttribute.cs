using System;

namespace PySharp.Attributes;

/// <summary>
/// Maps a C# method to a Python class method (static method on a class).
/// Example: AutoModelForCausalLM.from_pretrained() 
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class PyClassMethodAttribute : Attribute
{
    public PyClassMethodAttribute(string className, string methodName)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            throw new ArgumentException("Class name cannot be null or whitespace.", nameof(className));
        }
        if (string.IsNullOrWhiteSpace(methodName))
        {
            throw new ArgumentException("Method name cannot be null or whitespace.", nameof(methodName));
        }
        
        ClassName = className.Trim();
        MethodName = methodName.Trim();
    }

    public string ClassName { get; }
    public string MethodName { get; }
}

