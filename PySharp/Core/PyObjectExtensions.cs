using System;
using System.Collections.Generic;
using Python.Runtime;

namespace PySharp.Core;

/// <summary>
/// Extension methods for working with PyObjectHandle - call methods on Python objects directly.
/// </summary>
public static class PyObjectExtensions
{
    /// <summary>
    /// Call a method on the Python object with positional args
    /// </summary>
    public static T Call<T>(this PyObjectHandle handle, string methodName, params object?[] args)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        using var method = handle.PyObject.GetAttr(methodName);
        using var tuple = BuildArgs(args);
        using var result = method.Invoke(tuple);
        
        return (T)PythonValueConverter.FromPython(result, typeof(T))!;
    }

    /// <summary>
    /// Call a method with kwargs
    /// </summary>
    public static T CallWithKwargs<T>(this PyObjectHandle handle, string methodName, 
        object?[] args, Dictionary<string, object?> kwargs)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        using var method = handle.PyObject.GetAttr(methodName);
        using var tuple = BuildArgs(args);
        using var kw = BuildKwargs(kwargs);
        using var result = method.Invoke(tuple, kw);
        
        return (T)PythonValueConverter.FromPython(result, typeof(T))!;
    }

    /// <summary>
    /// Call a method that returns a PyObjectHandle
    /// </summary>
    public static PyObjectHandle CallPy(this PyObjectHandle handle, string methodName, params object?[] args)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        using var method = handle.PyObject.GetAttr(methodName);
        using var tuple = BuildArgs(args);
        var result = method.Invoke(tuple);
        
        return new PyObjectHandle(result);
    }

    /// <summary>
    /// Call a method with kwargs that returns a PyObjectHandle
    /// </summary>
    public static PyObjectHandle CallPyWithKwargs(this PyObjectHandle handle, string methodName,
        object?[] args, Dictionary<string, object?> kwargs)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        using var method = handle.PyObject.GetAttr(methodName);
        using var tuple = BuildArgs(args);
        using var kw = BuildKwargs(kwargs);
        var result = method.Invoke(tuple, kw);
        
        return new PyObjectHandle(result);
    }

    /// <summary>
    /// Invoke the object itself as callable (like tokenizer(...))
    /// </summary>
    public static PyObjectHandle Invoke(this PyObjectHandle handle, object?[] args, Dictionary<string, object?> kwargs)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        using var tuple = BuildArgs(args);
        using var kw = BuildKwargs(kwargs);
        var result = handle.PyObject.Invoke(tuple, kw);
        
        return new PyObjectHandle(result);
    }

    /// <summary>
    /// Get an attribute from the Python object
    /// </summary>
    public static T GetAttr<T>(this PyObjectHandle handle, string attrName)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        using var attr = handle.PyObject.GetAttr(attrName);
        return (T)PythonValueConverter.FromPython(attr, typeof(T))!;
    }

    /// <summary>
    /// Get an attribute as PyObjectHandle
    /// </summary>
    public static PyObjectHandle GetAttrPy(this PyObjectHandle handle, string attrName)
    {
        if (handle?.PyObject == null)
            throw new InvalidOperationException("PyObjectHandle is null or disposed.");

        using var gil = Py.GIL();
        var attr = handle.PyObject.GetAttr(attrName);
        return new PyObjectHandle(attr);
    }

    /// <summary>
    /// Call .to(device) - common for moving tensors
    /// </summary>
    public static PyObjectHandle To(this PyObjectHandle handle, PyObjectHandle device)
    {
        return handle.CallPy("to", device);
    }

    /// <summary>
    /// Unpack and call with **kwargs (for model.generate(**inputs, max_new_tokens=512))
    /// </summary>
    public static PyObjectHandle GenerateWithInputs(this PyObjectHandle model, 
        PyObjectHandle modelInputs, int maxNewTokens)
    {
        if (model?.PyObject == null || modelInputs?.PyObject == null)
            throw new InvalidOperationException("Handle is null or disposed.");

        using var gil = Py.GIL();
        
        // Get input_ids and attention_mask from model_inputs
        using var inputIds = modelInputs.PyObject.GetAttr("input_ids");
        using var attentionMask = modelInputs.PyObject.GetAttr("attention_mask");
        
        // Build kwargs
        var kwargs = new PyDict();
        kwargs["input_ids"] = inputIds;
        kwargs["attention_mask"] = attentionMask;
        kwargs["max_new_tokens"] = new PyInt(maxNewTokens);
        
        using var generateMethod = model.PyObject.GetAttr("generate");
        var result = generateMethod.Invoke(Array.Empty<PyObject>(), kwargs);
        
        return new PyObjectHandle(result);
    }

    /// <summary>
    /// Slice generated tokens to remove input tokens
    /// </summary>
    public static PyObjectHandle SliceNewTokens(this PyObjectHandle generatedIds, PyObjectHandle inputIds)
    {
        if (generatedIds?.PyObject == null || inputIds?.PyObject == null)
            throw new InvalidOperationException("Handle is null or disposed.");

        using var gil = Py.GIL();
        
        // Get input length
        using var shape = inputIds.PyObject.GetAttr("shape");
        var inputLen = shape.GetItem(1).As<int>();
        
        // Slice: generated_ids[0, input_len:]
        using var builtins = Py.Import("builtins");
        using var sliceFunc = builtins.GetAttr("slice");
        using var none = builtins.GetAttr("None");
        using var sliceObj = sliceFunc.Invoke(new PyInt(inputLen), none);
        
        using var firstBatch = generatedIds.PyObject.GetItem(0);
        var sliced = firstBatch.GetItem(sliceObj);
        
        return new PyObjectHandle(sliced);
    }

    private static PyTuple BuildArgs(object?[] args)
    {
        var pyArgs = new PyObject[args.Length];
        for (int i = 0; i < args.Length; i++)
        {
            pyArgs[i] = ToPyObject(args[i]);
        }
        return new PyTuple(pyArgs);
    }

    private static PyDict BuildKwargs(Dictionary<string, object?> kwargs)
    {
        var dict = new PyDict();
        foreach (var kv in kwargs)
        {
            dict[kv.Key] = ToPyObject(kv.Value);
        }
        return dict;
    }

    private static PyObject ToPyObject(object? value)
    {
        if (value is PyObjectHandle h && h.PyObject != null)
            return h.PyObject;
        if (value is bool b)
        {
            // Get Python's True/False directly
            using var builtins = Py.Import("builtins");
            return builtins.GetAttr(b ? "True" : "False");
        }
        if (value is PyObject py)
            return py;
        return PythonValueConverter.ToPython(value, value?.GetType());
    }
}
