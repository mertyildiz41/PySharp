using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading.Tasks;
using Python.Runtime;
using PySharp.Attributes;

namespace PySharp.Core;

/// <summary>
/// DispatchProxy for module-level access - supports calling class methods directly.
/// </summary>
public class PyModuleProxy : DispatchProxy
{
    private static readonly ConcurrentDictionary<MethodInfo, (PyClassMethodAttribute? ClassMethod, PyMethodAttribute? Method)> 
        MethodAttributeCache = new();
    
    private static readonly MethodInfo GenericTaskRunnerMethod =
        typeof(PyModuleProxy).GetMethod(nameof(RunGenericTaskInternal), BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Unable to find RunGenericTaskInternal helper.");

    private Type? _interfaceType;
    private PyModuleAttribute? _moduleAttribute;
    private PyObject? _module;

    internal void Initialize(Type interfaceType)
    {
        _interfaceType = interfaceType ?? throw new ArgumentNullException(nameof(interfaceType));
        _moduleAttribute = interfaceType.GetCustomAttribute<PyModuleAttribute>(inherit: true)
            ?? throw new InvalidOperationException(
                $"Interface '{interfaceType.FullName}' is missing the required [PyModule] attribute.");

        using var gil = Py.GIL();
        _module = Py.Import(_moduleAttribute.ModuleName);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
            throw new ArgumentNullException(nameof(targetMethod));

        EnsureReady();

        var (classMethodAttr, methodAttr) = ResolveMethodAttributes(targetMethod);
        var callArguments = args ?? Array.Empty<object?>();
        var returnType = targetMethod.ReturnType;

        if (typeof(Task).IsAssignableFrom(returnType))
        {
            return HandleAsyncInvocation(returnType, classMethodAttr, methodAttr, callArguments);
        }

        return ExecutePythonCall(returnType, classMethodAttr, methodAttr, callArguments);
    }

    private void EnsureReady()
    {
        if (_interfaceType is null || _moduleAttribute is null || _module is null)
            throw new InvalidOperationException("Proxy has not been initialized.");
    }

    private object HandleAsyncInvocation(Type taskType, PyClassMethodAttribute? classMethodAttr, 
        PyMethodAttribute? methodAttr, object?[] args)
    {
        if (taskType.IsGenericType)
        {
            var resultType = taskType.GenericTypeArguments[0];
            return RunGenericTask(resultType, () => ExecutePythonCall(resultType, classMethodAttr, methodAttr, args));
        }
        return Task.Run(() => ExecutePythonCall(typeof(void), classMethodAttr, methodAttr, args));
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
                    throw new InvalidOperationException($"Python returned null but '{typeof(T)}' cannot be null.");
                return default!;
            }
            return (T)outcome;
        });
    }

    private object? ExecutePythonCall(Type expectedReturnType, PyClassMethodAttribute? classMethodAttr,
        PyMethodAttribute? methodAttr, object?[] args)
    {
        using var gil = Py.GIL();

        PyObject? result = null;
        try
        {
            if (classMethodAttr != null)
            {
                // Call class method: Module.ClassName.method_name(args)
                using var pyClass = _module!.GetAttr(classMethodAttr.ClassName);
                using var pyMethod = pyClass.GetAttr(classMethodAttr.MethodName);
                using var pyArgs = BuildArgumentTuple(args);
                result = pyMethod.Invoke(pyArgs);
            }
            else if (methodAttr != null)
            {
                // Call module function: Module.function_name(args)
                using var pyMethod = _module!.GetAttr(methodAttr.PythonMethodName);
                using var pyArgs = BuildArgumentTuple(args);
                result = pyMethod.Invoke(pyArgs);
            }
            else
            {
                throw new InvalidOperationException("Method must have [PyClassMethod] or [PyMethod] attribute.");
            }

            return ConvertResult(result, expectedReturnType);
        }
        catch (PythonException ex)
        {
            var methodName = classMethodAttr != null 
                ? $"{classMethodAttr.ClassName}.{classMethodAttr.MethodName}" 
                : methodAttr?.PythonMethodName ?? "unknown";
            throw new InvalidOperationException(
                $"Python error while invoking '{methodName}': {ex.Message}", ex);
        }
        finally
        {
            // Don't dispose result if we're returning a PyObjectHandle
            if (expectedReturnType != typeof(PyObjectHandle) && 
                !(expectedReturnType.IsGenericType && expectedReturnType.GenericTypeArguments[0] == typeof(PyObjectHandle)))
            {
                result?.Dispose();
            }
        }
    }

    private static object? ConvertResult(PyObject? result, Type expectedReturnType)
    {
        if (expectedReturnType == typeof(void))
            return null;

        // Handle PyObjectHandle - return the Python object directly
        if (expectedReturnType == typeof(PyObjectHandle))
        {
            if (result is null || result.IsNone())
                return null;
            return new PyObjectHandle(result);
        }

        // Handle Task<PyObjectHandle>
        if (expectedReturnType.IsGenericType && 
            expectedReturnType.GetGenericTypeDefinition() == typeof(Task<>) &&
            expectedReturnType.GenericTypeArguments[0] == typeof(PyObjectHandle))
        {
            if (result is null || result.IsNone())
                return null;
            return new PyObjectHandle(result);
        }

        // Standard JSON conversion for simple types
        return PythonValueConverter.FromPython(result, expectedReturnType);
    }

    private static PyTuple BuildArgumentTuple(object?[] args)
    {
        var pyArgs = new PyObject[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            // Handle PyObjectHandle - pass the actual Python object
            if (args[i] is PyObjectHandle handle && handle.PyObject != null)
            {
                pyArgs[i] = handle.PyObject;
            }
            else
            {
                var declaredType = args[i]?.GetType();
                pyArgs[i] = PythonValueConverter.ToPython(args[i], declaredType);
            }
        }
        return new PyTuple(pyArgs);
    }

    private (PyClassMethodAttribute? ClassMethod, PyMethodAttribute? Method) ResolveMethodAttributes(MethodInfo targetMethod)
    {
        return MethodAttributeCache.GetOrAdd(targetMethod, info =>
        {
            var classMethodAttr = info.GetCustomAttribute<PyClassMethodAttribute>(inherit: true);
            var methodAttr = info.GetCustomAttribute<PyMethodAttribute>(inherit: true);

            if (classMethodAttr is null && methodAttr is null)
            {
                throw new InvalidOperationException(
                    $"Method '{info.Name}' must have [PyClassMethod] or [PyMethod] attribute.");
            }

            return (classMethodAttr, methodAttr);
        });
    }
}

