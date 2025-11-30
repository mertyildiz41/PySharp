using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Python.Runtime;

namespace PySharp.Core;

/// <summary>
/// Handles conversions between CLR objects and Python objects via JSON serialization.
/// This approach guarantees parity for primitive values, sequences, dictionaries, and complex types.
/// </summary>
internal static class PythonValueConverter
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly Lazy<PyObject> JsonModule = new(() =>
    {
        using var gil = Py.GIL();
        // pythonnet 3.x manages reference counting automatically
        return Py.Import("json");
    });

    private static readonly Lazy<PyObject> JsonLoads = new(() =>
    {
        using var gil = Py.GIL();
        return JsonModule.Value.GetAttr("loads");
    });

    private static readonly Lazy<PyObject> JsonDumps = new(() =>
    {
        using var gil = Py.GIL();
        return JsonModule.Value.GetAttr("dumps");
    });

    public static PyObject ToPython(object? value, Type? declaredType = null)
    {
        var effectiveType = value?.GetType() ?? declaredType ?? typeof(object);
        var jsonPayload = JsonSerializer.Serialize(value, effectiveType, SerializerOptions);
        using var jsonString = new PyString(jsonPayload);
        return JsonLoads.Value.Invoke(jsonString);
    }

    public static object? FromPython(PyObject? value, Type expectedType)
    {
        if (expectedType == typeof(void))
        {
            return null;
        }

        if (value is null || value.IsNone())
        {
            if (IsNonNullable(expectedType))
            {
                throw new InvalidOperationException(
                    $"Python returned null/None but '{expectedType.FullName}' cannot be null.");
            }

            return null;
        }

        using var jsonPayload = JsonDumps.Value.Invoke(value);
        var json = jsonPayload.As<string>();

        try
        {
            return JsonSerializer.Deserialize(json, expectedType, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"Failed to convert Python response '{json}' into '{expectedType.FullName}'.",
                ex);
        }
    }

    private static bool IsNonNullable(Type type)
    {
        return type.IsValueType && Nullable.GetUnderlyingType(type) is null;
    }
}

