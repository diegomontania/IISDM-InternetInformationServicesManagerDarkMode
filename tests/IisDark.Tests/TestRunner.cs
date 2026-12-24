using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace IisDark.Tests
{
    internal static class TestRunner
    {
        public static int Run(IEnumerable<KeyValuePair<string, Action>> tests)
        {
            int passed = 0;
            int failed = 0;
            foreach (KeyValuePair<string, Action> test in tests)
            {
                Stopwatch stopwatch = Stopwatch.StartNew();
                try
                {
                    test.Value();
                    passed++;
                    Console.WriteLine("[PASS] " + test.Key + " (" + stopwatch.ElapsedMilliseconds + " ms)");
                }
                catch (Exception exception)
                {
                    failed++;
                    Console.WriteLine("[FAIL] " + test.Key + " (" + stopwatch.ElapsedMilliseconds + " ms)");
                    Console.WriteLine(exception);
                }
            }

            Console.WriteLine();
            Console.WriteLine("Resumo: " + passed + " passaram, " + failed + " falharam.");
            return failed == 0 ? 0 : 1;
        }
    }

    internal static class Assert
    {
        public static void IsTrue(bool condition, string message = null)
        {
            if (!condition)
            {
                throw new AssertionException(message ?? "Esperava true, recebi false.");
            }
        }

        public static void IsFalse(bool condition, string message = null)
        {
            if (condition)
            {
                throw new AssertionException(message ?? "Esperava false, recebi true.");
            }
        }

        public static void IsNotNull(object value, string message = null)
        {
            if (value == null)
            {
                throw new AssertionException(message ?? "Esperava um valor não nulo.");
            }
        }

        public static void IsNull(object value, string message = null)
        {
            if (value != null)
            {
                throw new AssertionException(
                    (message == null ? string.Empty : message + " ")
                    + "Esperava null, recebi: " + value);
            }
        }

        public static void AreEqual<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new AssertionException(
                    (message == null ? string.Empty : message + " ")
                    + "Esperado: " + Format(expected) + "; recebido: " + Format(actual));
            }
        }

        public static void AreNotEqual<T>(T notExpected, T actual, string message = null)
        {
            if (EqualityComparer<T>.Default.Equals(notExpected, actual))
            {
                throw new AssertionException(
                    (message == null ? string.Empty : message + " ")
                    + "Não esperava: " + Format(actual));
            }
        }

        public static void Fail(string message)
        {
            throw new AssertionException(message);
        }

        private static string Format(object value)
        {
            return value == null ? "<null>" : value.ToString();
        }
    }

    internal sealed class AssertionException : Exception
    {
        public AssertionException(string message)
            : base(message)
        {
        }
    }
}
