using System;
using System.Collections.Concurrent;
using Python.Runtime;

namespace PySharp.Core;

/// <summary>
/// Represents a handle to a Python object that can be stored and passed between method calls.
/// This allows returning complex Python objects (like models) and passing them to other methods.
/// </summary>
public sealed class PyObjectHandle : IDisposable
{
    private static readonly ConcurrentDictionary<string, PyObject> ObjectStore = new();
    private static long _counter;

    internal PyObject? PyObject { get; private set; }
    public string Id { get; }
    public bool IsValid => PyObject != null && !PyObject.IsNone();

    internal PyObjectHandle(PyObject pyObject)
    {
        Id = $"pyobj_{System.Threading.Interlocked.Increment(ref _counter)}";
        PyObject = pyObject;
        ObjectStore[Id] = pyObject;
    }

    internal static PyObjectHandle? FromId(string id)
    {
        if (ObjectStore.TryGetValue(id, out var pyObject))
        {
            return new PyObjectHandle(pyObject) { };
        }
        return null;
    }

    internal static PyObject? GetPyObject(string id)
    {
        ObjectStore.TryGetValue(id, out var pyObject);
        return pyObject;
    }

    public void Dispose()
    {
        if (PyObject != null)
        {
            ObjectStore.TryRemove(Id, out _);
            try
            {
                using var gil = Py.GIL();
                PyObject.Dispose();
            }
            catch { }
            PyObject = null;
        }
    }

    public override string ToString() => $"PyObjectHandle({Id}, Valid={IsValid})";
}

