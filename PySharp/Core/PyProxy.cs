using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Python.Runtime;
using PySharp.Attributes;

namespace PySharp.Core;

/// <summary>
/// DispatchProxy implementation that forwards interface calls to Python objects.
/// </summary>
public class PyProxy : DispatchProxy
{
    private static readonly ConcurrentDictionary<MethodInfo, PyMethodAttribute> MethodAttributeCache = new();
    private static readonly MethodInfo GenericTaskRunnerMethod =
        typeof(PyProxy).GetMethod(nameof(RunGenericTaskInternal), BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Unable to find RunGenericTaskInternal helper.");

    private Type? _interfaceType;
    private PyClassAttribute? _classAttribute;
    private PyObject? _pythonInstance;

    internal void Initialize(Type interfaceType)
    {
        _interfaceType = interfaceType ?? throw new ArgumentNullException(nameof(interfaceType));
        _classAttribute = interfaceType.GetCustomAttribute<PyClassAttribute>(inherit: true)
                          ?? throw new InvalidOperationException(
                              $"Interface '{interfaceType.FullName}' is missing the required [PyClass] attribute.");

        CreatePythonInstance();
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
        {
            throw new ArgumentNullException(nameof(targetMethod));
        }

        EnsureReady();

        var methodAttribute = ResolveMethodAttribute(targetMethod);
        var callArguments = args ?? Array.Empty<object?>();
        var returnType = targetMethod.ReturnType;

        if (typeof(Task).IsAssignableFrom(returnType))
        {
            return HandleAsyncInvocation(returnType, methodAttribute, callArguments);
        }

        return ExecutePythonCall(returnType, methodAttribute, callArguments);
    }

    private void EnsureReady()
    {
        if (_interfaceType is null || _classAttribute is null || _pythonInstance is null)
        {
            throw new InvalidOperationException("Proxy has not been initialized. Use PyWrapperFactory to create instances.");
        }
    }

    private object HandleAsyncInvocation(Type taskType, PyMethodAttribute methodAttribute, object?[] args)
    {
        if (taskType.IsGenericType)
        {
            var resultType = taskType.GenericTypeArguments[0];
            return RunGenericTask(resultType, () => ExecutePythonCall(resultType, methodAttribute, args));
        }

        return Task.Run(() => ExecutePythonCall(typeof(void), methodAttribute, args));
    }

    private static object RunGenericTask(Type resultType, Func<object?> executor)
    {
        var method = GenericTaskRunnerMethod.MakeGenericMethod(resultType);
        return method.Invoke(null, new object[] { executor })!;
    }

    private static Task<T> RunGenericTaskInternal<T>(Func<object?> executor)
    {
        return Task.Run(() =>
        {
            var outcome = executor();
            if (outcome is null)
            {
                if (typeof(T).IsValueType && Nullable.GetUnderlyingType(typeof(T)) is null)
                {
                    throw new InvalidOperationException($"Python returned null but '{typeof(T)}' cannot be null.");
                }

                return default!;
            }

            return (T)outcome;
        });
    }

    private object? ExecutePythonCall(Type expectedReturnType, PyMethodAttribute methodAttribute, object?[] args)
    {
        using var gil = Py.GIL();
        using var pyMethod = GetPythonMethod(methodAttribute);
        using var pyArgs = BuildArgumentTuple(args);

        PyObject? result = null;

        try
        {
            result = pyMethod.Invoke(pyArgs);
            return PythonValueConverter.FromPython(result, expectedReturnType);
        }
        catch (PythonException ex)
        {
            throw new InvalidOperationException(
                $"Python error while invoking '{methodAttribute.PythonMethodName}' " +
                $"on class '{_classAttribute!.PythonClassName}': {ex.Message}",
                ex);
        }
        finally
        {
            result?.Dispose();
        }
    }

    private PyObject GetPythonMethod(PyMethodAttribute methodAttribute)
    {
        try
        {
            return _pythonInstance!.GetAttr(methodAttribute.PythonMethodName);
        }
        catch (PythonException ex)
        {
            throw new MissingMethodException(
                $"Python method '{methodAttribute.PythonMethodName}' was not found on class '{_classAttribute!.PythonClassName}'.",
                ex);
        }
    }

    private static PyTuple BuildArgumentTuple(IReadOnlyList<object?> args)
    {
        var pyArgs = new PyObject[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            var declaredType = args[i]?.GetType();
            pyArgs[i] = PythonValueConverter.ToPython(args[i], declaredType);
        }

        return new PyTuple(pyArgs);
    }

    private PyMethodAttribute ResolveMethodAttribute(MethodInfo targetMethod)
    {
        return MethodAttributeCache.GetOrAdd(targetMethod, info =>
        {
            var attribute = info.GetCustomAttribute<PyMethodAttribute>(inherit: true);
            if (attribute is null)
            {
                throw new InvalidOperationException(
                    $"Method '{info.Name}' on interface '{_interfaceType!.FullName}' must be decorated with [PyMethod].");
            }

            return attribute;
        });
    }

    private void CreatePythonInstance()
    {
        using var gil = Py.GIL();
        var module = PythonModuleCache.GetModule(_classAttribute!.ModuleName);
        PyObject? pythonType = null;

        try
        {
            pythonType = module.GetAttr(_classAttribute.PythonClassName);
        }
        catch (PythonException ex)
        {
            throw new InvalidOperationException(
                $"Python class '{_classAttribute.PythonClassName}' was not found in module '{_classAttribute.ModuleName}'.",
                ex);
        }

        try
        {
            // pythonnet 3.x manages reference counting automatically
            _pythonInstance = pythonType.Invoke();
        }
        catch (PythonException ex)
        {
            throw new InvalidOperationException(
                $"Failed to instantiate Python class '{_classAttribute.PythonClassName}'.",
                ex);
        }
        finally
        {
            pythonType?.Dispose();
        }
    }

    private void DisposePythonInstance()
    {
        if (_pythonInstance is null)
        {
            return;
        }

        try
        {
            using var gil = Py.GIL();
            _pythonInstance.Dispose();
        }
        catch
        {
            // Suppress shutdown-time errors.
        }
        finally
        {
            _pythonInstance = null;
        }
    }

    ~PyProxy()
    {
        DisposePythonInstance();
    }
}

