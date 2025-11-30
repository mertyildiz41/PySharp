using System;
using System.Reflection;
using PySharp.Attributes;

namespace PySharp.Core;

/// <summary>
/// Entry point for creating strongly-typed Python wrappers.
/// Supports both [PyClass] (instance-based) and [PyModule] (direct module access).
/// </summary>
public static class PyWrapperFactory
{
    public static T Create<T>() where T : class
    {
        var interfaceType = typeof(T);
        PythonEngineInitializer.Initialize();

        if (!interfaceType.IsInterface)
        {
            throw new InvalidOperationException(
                $"Type '{interfaceType.FullName}' must be an interface to be wrapped.");
        }

        // Check if it's a module-level interface
        var moduleAttr = interfaceType.GetCustomAttribute<PyModuleAttribute>(inherit: true);
        if (moduleAttr != null)
        {
            return CreateModuleProxy<T>(interfaceType);
        }

        // Otherwise, use class-based proxy
        var classAttr = interfaceType.GetCustomAttribute<PyClassAttribute>(inherit: true);
        if (classAttr != null)
        {
            return CreateClassProxy<T>(interfaceType);
        }

        throw new InvalidOperationException(
            $"Interface '{interfaceType.FullName}' must be decorated with [PyClass] or [PyModule].");
    }

    private static T CreateClassProxy<T>(Type interfaceType) where T : class
    {
        ValidateClassInterface(interfaceType);

        var proxyInstance = DispatchProxy.Create<T, PyProxy>()
            ?? throw new InvalidOperationException("Unable to create DispatchProxy instance.");

        var pyProxy = (PyProxy)(object)proxyInstance;
        pyProxy.Initialize(interfaceType);
        return proxyInstance;
    }

    private static T CreateModuleProxy<T>(Type interfaceType) where T : class
    {
        ValidateModuleInterface(interfaceType);

        var proxyInstance = DispatchProxy.Create<T, PyModuleProxy>()
            ?? throw new InvalidOperationException("Unable to create DispatchProxy instance.");

        var pyModuleProxy = (PyModuleProxy)(object)proxyInstance;
        pyModuleProxy.Initialize(interfaceType);
        return proxyInstance;
    }

    private static void ValidateClassInterface(Type interfaceType)
    {
        foreach (var method in interfaceType.GetMethods())
        {
            if (method.GetCustomAttribute<PyMethodAttribute>(inherit: true) is null)
            {
                throw new InvalidOperationException(
                    $"Method '{method.Name}' on '{interfaceType.FullName}' must be decorated with [PyMethod].");
            }
        }
    }

    private static void ValidateModuleInterface(Type interfaceType)
    {
        foreach (var method in interfaceType.GetMethods())
        {
            var hasClassMethod = method.GetCustomAttribute<PyClassMethodAttribute>(inherit: true) != null;
            var hasMethod = method.GetCustomAttribute<PyMethodAttribute>(inherit: true) != null;

            if (!hasClassMethod && !hasMethod)
            {
                throw new InvalidOperationException(
                    $"Method '{method.Name}' on '{interfaceType.FullName}' must be decorated with [PyClassMethod] or [PyMethod].");
            }
        }
    }
}
