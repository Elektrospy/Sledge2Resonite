using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Tests;

/// <summary>Minimal test runner, so the project needs no packages.</summary>
internal static class TestRunner
{
    private static readonly List<(string Name, Action Body)> Tests = new();

    public static void Add(string name, Action body) => Tests.Add((name, body));

    public static int Run()
    {
        int failed = 0;
        foreach ((string name, Action body) in Tests)
        {
            try
            {
                body();
                Console.WriteLine($"  pass  {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"  FAIL  {name}\n        {ex.Message}");
            }
        }

        Console.WriteLine($"\n{Tests.Count - failed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}

internal static class Assert
{
    public static void Equal<T>(T expected, T actual, string what = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception($"{what} expected <{expected}> but was <{actual}>");
        }
    }

    public static void True(bool condition, string what = "") => Equal(true, condition, what);

    public static void False(bool condition, string what = "") => Equal(false, condition, what);

    public static void Throws<TException>(Action body, string what = "") where TException : Exception
    {
        try
        {
            body();
        }
        catch (TException)
        {
            return;
        }

        throw new Exception($"{what} expected {typeof(TException).Name} but nothing was thrown");
    }

    /// <summary>Like <see cref="Throws{TException}"/>, and returns the exception so its message can be checked.</summary>
    public static TException ThrowsAndReturn<TException>(Action body, string what = "") where TException : Exception
    {
        try
        {
            body();
        }
        catch (TException ex)
        {
            return ex;
        }

        throw new Exception($"{what} expected {typeof(TException).Name} but nothing was thrown");
    }

    public static void Null(object value, string what = "")
    {
        if (value != null)
        {
            throw new Exception($"{what} expected null but was <{value}>");
        }
    }

    public static void Floats(float[] expected, float[] actual, string what = "")
    {
        if (actual == null || expected.Length != actual.Length
            || expected.Zip(actual, (e, a) => Math.Abs(e - a) > 1e-4f).Any(differs => differs))
        {
            string shown = actual == null ? "null" : string.Join(" ", actual);
            throw new Exception($"{what} expected <{string.Join(" ", expected)}> but was <{shown}>");
        }
    }
}
