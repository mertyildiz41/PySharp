using System.Threading.Tasks;
using PySharp.Attributes;

namespace PySharp.Examples;

[PyClass("math_ops")]
public interface IMathOps
{
    [PyMethod("add")]
    int Add(int a, int b);

    [PyMethod("mul")]
    int Multiply(int a, int b);

    [PyMethod("mul")]
    Task<int> MultiplyAsync(int a, int b);
}

