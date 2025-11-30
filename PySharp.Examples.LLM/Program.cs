using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PySharp.Core;

namespace PySharp.Examples.LLM;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        Console.WriteLine("╔══════════════════════════════════════════════════════════════╗");
        Console.WriteLine("║   PySharp - Direct Transformers API (Pure C#, No Wrapper!)   ║");
        Console.WriteLine("╚══════════════════════════════════════════════════════════════╝");
        Console.WriteLine();

        // Initialize Python engine
        var pythonPaths = ResolvePythonSearchPaths().ToArray();
        PythonEngineInitializer.Initialize(extraPaths: pythonPaths);

        // Direct access to transformers module
        var transformers = PyWrapperFactory.Create<ITransformers>();

        var modelName = args.Length > 0 ? args[0] : "Qwen/Qwen2.5-0.5B-Instruct";

        Console.WriteLine($"Loading: {modelName}");
        Console.WriteLine();

        // Load model and tokenizer directly
        var model = await transformers.LoadModelAsync(modelName);
        var tokenizer = await transformers.LoadTokenizerAsync(modelName);

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✓ Model and tokenizer loaded!");
        Console.ResetColor();
        Console.WriteLine();

        // ═══════════════════════════════════════════════════════════════
        // Example 1: Simple Generation - All in C#!
        // ═══════════════════════════════════════════════════════════════
        Console.WriteLine("─────────────────────────────────────────────────────────────────");
        Console.WriteLine("Example 1: Simple Generation");
        Console.WriteLine("─────────────────────────────────────────────────────────────────");

        // Build messages list in C#
        var messages1 = new List<Dictionary<string, string>>
        {
            new() { ["role"] = "user", ["content"] = "Give me a short introduction to large language models." }
        };

        var response1 = Generate(model, tokenizer, messages1, maxNewTokens: 256);
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(response1);
        Console.ResetColor();
        Console.WriteLine();

        // ═══════════════════════════════════════════════════════════════
        // Example 2: With System Message
        // ═══════════════════════════════════════════════════════════════
        Console.WriteLine("─────────────────────────────────────────────────────────────────");
        Console.WriteLine("Example 2: Code Generation");
        Console.WriteLine("─────────────────────────────────────────────────────────────────");

        var messages2 = new List<Dictionary<string, string>>
        {
            new() { ["role"] = "system", ["content"] = "You are a helpful coding assistant. Be concise." },
            new() { ["role"] = "user", ["content"] = "Write a C# function to calculate factorial." }
        };

        var response2 = Generate(model, tokenizer, messages2, maxNewTokens: 512);
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(response2);
        Console.ResetColor();
        Console.WriteLine();

        // ═══════════════════════════════════════════════════════════════
        // Example 3: Multi-turn Chat
        // ═══════════════════════════════════════════════════════════════
        Console.WriteLine("─────────────────────────────────────────────────────────────────");
        Console.WriteLine("Example 3: Multi-turn Chat");
        Console.WriteLine("─────────────────────────────────────────────────────────────────");

        var messages3 = new List<Dictionary<string, string>>
        {
            new() { ["role"] = "system", ["content"] = "You are a math tutor." },
            new() { ["role"] = "user", ["content"] = "What is the Pythagorean theorem?" },
            new() { ["role"] = "assistant", ["content"] = "In a right triangle: a² + b² = c²" },
            new() { ["role"] = "user", ["content"] = "Give me an example with numbers." }
        };

        var response3 = Generate(model, tokenizer, messages3, maxNewTokens: 256);
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(response3);
        Console.ResetColor();
        Console.WriteLine();

        // Clean up
        model.Dispose();
        tokenizer.Dispose();

        Console.WriteLine("─────────────────────────────────────────────────────────────────");
        Console.WriteLine("Done! (Pure C# - no Python wrapper files, no helper classes)");
    }

    /// <summary>
    /// Generate response - all logic in C#, directly calling Python APIs
    /// </summary>
    private static string Generate(
        PyObjectHandle model,
        PyObjectHandle tokenizer,
        List<Dictionary<string, string>> messages,
        int maxNewTokens = 512)
    {
        // 1. Apply chat template
        var text = tokenizer.CallWithKwargs<string>(
            "apply_chat_template",
            new object[] { messages },
            new Dictionary<string, object?>
            {
                ["tokenize"] = false,
                ["add_generation_prompt"] = true
            }
        );

        // 2. Tokenize - call tokenizer([text], return_tensors="pt")
        using var modelInputs = tokenizer.Invoke(
            new object[] { new[] { text } },
            new Dictionary<string, object?> { ["return_tensors"] = "pt" }
        );

        // 3. Move to device - modelInputs.to(model.device)
        using var device = model.GetAttrPy("device");
        using var inputsOnDevice = modelInputs.To(device);

        // 4. Get input_ids for later slicing
        using var inputIds = inputsOnDevice.GetAttrPy("input_ids");

        // 5. Generate - model.generate(**inputs, max_new_tokens=N)
        using var generatedIds = model.GenerateWithInputs(inputsOnDevice, maxNewTokens);

        // 6. Slice to get only new tokens
        using var newTokens = generatedIds.SliceNewTokens(inputIds);

        // 7. Add batch dimension back with unsqueeze(0)
        using var batched = newTokens.CallPy("unsqueeze", 0);

        // 8. Decode - tokenizer.batch_decode(tokens, skip_special_tokens=True)
        var decoded = tokenizer.CallWithKwargs<List<string>>(
            "batch_decode",
            new object[] { batched },
            new Dictionary<string, object?> { ["skip_special_tokens"] = true }
        );

        return decoded[0];
    }

    private static IEnumerable<string> ResolvePythonSearchPaths()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "python"),
            Path.Combine(AppContext.BaseDirectory, "python"),
            Environment.GetEnvironmentVariable("PYSHARP_PYTHON_PATH")
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var fullPath = Path.GetFullPath(candidate);
            if (Directory.Exists(fullPath)) yield return fullPath;
        }
    }
}
