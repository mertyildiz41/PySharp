using System.Threading.Tasks;
using PySharp.Attributes;
using PySharp.Core;

namespace PySharp.Examples.LLM;

/// <summary>
/// Direct access to HuggingFace transformers module - NO Python wrapper code needed!
/// Uses [PyModule] and [PyClassMethod] to call transformers API directly.
/// </summary>
[PyModule("transformers")]
public interface ITransformers
{
    /// <summary>
    /// Calls AutoModelForCausalLM.from_pretrained() directly
    /// </summary>
    [PyClassMethod("AutoModelForCausalLM", "from_pretrained")]
    PyObjectHandle LoadModel(string modelName);

    [PyClassMethod("AutoModelForCausalLM", "from_pretrained")]
    Task<PyObjectHandle> LoadModelAsync(string modelName);

    /// <summary>
    /// Calls AutoTokenizer.from_pretrained() directly  
    /// </summary>
    [PyClassMethod("AutoTokenizer", "from_pretrained")]
    PyObjectHandle LoadTokenizer(string modelName);

    [PyClassMethod("AutoTokenizer", "from_pretrained")]
    Task<PyObjectHandle> LoadTokenizerAsync(string modelName);
}

/// <summary>
/// Direct access to torch module
/// </summary>
[PyModule("torch")]
public interface ITorch
{
    [PyClassMethod("cuda", "is_available")]
    bool IsCudaAvailable();
}
