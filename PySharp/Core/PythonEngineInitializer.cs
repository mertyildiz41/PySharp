using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Python.Runtime;

namespace PySharp.Core;

/// <summary>
/// Ensures the Python runtime is initialized exactly once and that the
/// appropriate module search paths are added in a thread-safe manner.
/// </summary>
public static class PythonEngineInitializer
{
    private static readonly object SyncRoot = new();
    private static bool _initialized;
    private static bool _shutdownHooked;

    /// <summary>
    /// Initializes the Python engine if it has not been initialized already.
    /// </summary>
    /// <param name="pythonHome">Optional PYTHONHOME override.</param>
    /// <param name="extraPaths">Additional directories to inject into sys.path.</param>
    public static void Initialize(
        string? pythonHome = null,
        IEnumerable<string>? extraPaths = null)
    {
        if (_initialized)
        {
            return;
        }

        lock (SyncRoot)
        {
            if (_initialized)
            {
                return;
            }

            // Auto-detect Python DLL if not already set
            if (string.IsNullOrEmpty(Runtime.PythonDLL))
            {
                var pythonDll = FindPythonLibrary();
                if (!string.IsNullOrEmpty(pythonDll))
                {
                    Runtime.PythonDLL = pythonDll;
                }
            }

            if (!string.IsNullOrWhiteSpace(pythonHome))
            {
                PythonEngine.PythonHome = pythonHome;
            }

            PythonEngine.Initialize();
            PythonEngine.BeginAllowThreads();

            using (Py.GIL())
            {
                var normalizedPaths = Normalize(extraPaths);
                if (normalizedPaths.Count > 0)
                {
                    using var sys = Py.Import("sys");
                    using var rawPath = sys.GetAttr("path");
                    using var sysPath = new PyList(rawPath);

                    foreach (var path in normalizedPaths)
                    {
                        using var pyPath = new PyString(path);
                        if (!sysPath.Contains(pyPath))
                        {
                            // Prepend to make sure our modules win.
                            sysPath.Insert(0, pyPath);
                        }
                    }
                }
            }

            if (!_shutdownHooked)
            {
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Shutdown();
                AppDomain.CurrentDomain.DomainUnload += (_, _) => Shutdown();
                _shutdownHooked = true;
            }

            _initialized = true;
        }
    }

    private static IReadOnlyCollection<string> Normalize(IEnumerable<string>? paths)
    {
        if (paths is null)
        {
            return Array.Empty<string>();
        }

        return paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path))
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void Shutdown()
    {
        lock (SyncRoot)
        {
            if (!_initialized)
            {
                return;
            }

            PythonEngine.Shutdown();
            _initialized = false;
        }
    }

    /// <summary>
    /// Auto-detect the Python shared library path.
    /// Users must have Python installed on their system.
    /// </summary>
    private static string? FindPythonLibrary()
    {
        // Check environment variable first
        var envDll = Environment.GetEnvironmentVariable("PYTHONNET_PYDLL");
        if (!string.IsNullOrEmpty(envDll) && File.Exists(envDll))
        {
            return envDll;
        }

        // Try multiple Python executables in order of preference
        var pythonExecutables = GetPythonExecutableCandidates();
        
        foreach (var pythonCmd in pythonExecutables)
        {
            var result = TryFindPythonLibraryFrom(pythonCmd);
            if (!string.IsNullOrEmpty(result))
            {
                return result;
            }
        }

        return null;
    }

    private static IEnumerable<string> GetPythonExecutableCandidates()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            yield return "python";
            yield return "python3";
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            // Prefer Homebrew Python 3.12 (stable, well-supported by pythonnet)
            yield return "/opt/homebrew/bin/python3.12";
            yield return "/opt/homebrew/bin/python3.11";
            yield return "/opt/homebrew/bin/python3.10";
            yield return "/usr/local/bin/python3.12";
            yield return "/usr/local/bin/python3.11";
            yield return "/usr/local/bin/python3.10";
            // Generic Homebrew Python (may be 3.14 which is not yet supported)
            yield return "/opt/homebrew/bin/python3";
            yield return "/usr/local/bin/python3";
            // System Python
            yield return "python3";
            yield return "/usr/bin/python3";
        }
        else // Linux
        {
            yield return "python3.12";
            yield return "python3.11";
            yield return "python3.10";
            yield return "python3";
            yield return "/usr/bin/python3";
        }
    }

    private static string? TryFindPythonLibraryFrom(string pythonCmd)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = pythonCmd,
                Arguments = "-c \"import sysconfig; import sys; " +
                           "libdir = sysconfig.get_config_var('LIBDIR') or ''; " +
                           "ldlib = sysconfig.get_config_var('LDLIBRARY') or ''; " +
                           "prefix = sys.prefix; " +
                           "version = f'{sys.version_info.major}.{sys.version_info.minor}'; " +
                           "print(f'{libdir}|{ldlib}|{prefix}|{version}')\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null) return null;

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();

            if (process.ExitCode != 0 || string.IsNullOrEmpty(output))
            {
                return null;
            }

            var parts = output.Split('|');
            if (parts.Length < 4) return null;

            var libDir = parts[0];
            var ldLibrary = parts[1];
            var prefix = parts[2];
            var version = parts[3];

            // Check if Python version is supported by pythonnet (3.7-3.13)
            if (Version.TryParse(version, out var pyVersion))
            {
                if (pyVersion.Major != 3 || pyVersion.Minor < 7 || pyVersion.Minor > 13)
                {
                    // Skip unsupported Python versions
                    return null;
                }
            }

            // Try various possible locations for the Python shared library
            var candidates = new List<string>();

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                candidates.Add(Path.Combine(prefix, $"python{version.Replace(".", "")}.dll"));
                candidates.Add(Path.Combine(prefix, "DLLs", $"python{version.Replace(".", "")}.dll"));
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                // macOS: Check framework locations first
                candidates.Add(Path.Combine(libDir, ldLibrary));
                candidates.Add(Path.Combine(libDir, $"libpython{version}.dylib"));
                candidates.Add(Path.Combine(prefix, "lib", $"libpython{version}.dylib"));
                // Framework Python bundle
                candidates.Add(Path.Combine(prefix, "Python"));
                // Homebrew locations (Apple Silicon)
                candidates.Add($"/opt/homebrew/opt/python@{version}/Frameworks/Python.framework/Versions/{version}/lib/libpython{version}.dylib");
                candidates.Add($"/opt/homebrew/opt/python@{version}/Frameworks/Python.framework/Versions/{version}/Python");
                // Homebrew locations (Intel)
                candidates.Add($"/usr/local/opt/python@{version}/Frameworks/Python.framework/Versions/{version}/lib/libpython{version}.dylib");
                candidates.Add($"/usr/local/opt/python@{version}/Frameworks/Python.framework/Versions/{version}/Python");
                // Xcode Python
                candidates.Add($"/Applications/Xcode.app/Contents/Developer/Library/Frameworks/Python3.framework/Versions/{version}/lib/libpython{version}.dylib");
            }
            else // Linux
            {
                candidates.Add(Path.Combine(libDir, ldLibrary));
                candidates.Add(Path.Combine(libDir, $"libpython{version}.so"));
                candidates.Add($"/usr/lib/x86_64-linux-gnu/libpython{version}.so");
                candidates.Add($"/usr/lib/libpython{version}.so");
            }

            foreach (var candidate in candidates)
            {
                if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        catch
        {
            // This Python executable doesn't work, try the next one
        }

        return null;
    }
}

