#if NETFRAMEWORK
// N.I.N.A. 2 runs on .NET Framework 4.8. These members exist in .NET 8 and are supplied here with the same behaviour.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace System.Runtime.CompilerServices {
    internal static class IsExternalInit { }

    internal static class RuntimeHelpers {
        public static T[] GetSubArray<T>(T[] array, Range range) {
            int start = range.Start.GetOffset(array.Length), length = range.End.GetOffset(array.Length) - start;
            var part = new T[length];
            Array.Copy(array, start, part, 0, length);
            return part;
        }
    }
}

namespace System {
    internal readonly struct Index {
        private readonly int value;
        public Index(int value, bool fromEnd = false) => this.value = fromEnd ? ~value : value;
        public static Index Start => new(0);
        public static Index End => new(0, true);
        public bool IsFromEnd => value < 0;
        public int Value => value < 0 ? ~value : value;
        public int GetOffset(int length) => value < 0 ? length + value + 1 : value;
        public static implicit operator Index(int value) => new(value);
    }

    internal readonly struct Range {
        public Range(Index start, Index end) { Start = start; End = end; }
        public Index Start { get; }
        public Index End { get; }
        public static Range StartAt(Index start) => new(start, Index.End);
        public static Range EndAt(Index end) => new(Index.Start, end);
        public static Range All => new(Index.Start, Index.End);
    }

    internal static class NetFrameworkMembers {
        extension(double) {
            public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        }
        extension(float) {
            public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        }
        extension(Path) {
            // "C:\x" and "\\server\x" are complete; "C:x" and "\x" depend on the current folder.
            public static bool IsPathFullyQualified(string path) => path.Length >= 2 && (path[0] is '\\' or '/'
                ? path[1] is '\\' or '/' : path.Length >= 3 && path[1] == ':' && (path[2] is '\\' or '/'));
        }
        extension(Math) {
            public static double Asinh(double value) => Math.Sign(value) * Math.Log(Math.Abs(value) + Math.Sqrt(value * value + 1));
            public static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
            public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        }

        public static bool Contains(this string text, string value, StringComparison comparison) => text.IndexOf(value, comparison) >= 0;
        public static bool Contains(this string text, char value) => text.IndexOf(value) >= 0;
        public static bool StartsWith(this string text, char value) => text.Length > 0 && text[0] == value;
        public static bool EndsWith(this string text, char value) => text.Length > 0 && text[text.Length - 1] == value;
        public static string Replace(this string text, string oldValue, string newValue, StringComparison comparison) {
            int from = 0, at;
            var result = new StringBuilder();
            while ((at = text.IndexOf(oldValue, from, comparison)) >= 0) {
                result.Append(text, from, at - from).Append(newValue);
                from = at + oldValue.Length;
            }
            return result.Append(text, from, text.Length - from).ToString();
        }
        public static string[] Split(this string text, char separator, int count, StringSplitOptions options = StringSplitOptions.None) => text.Split(new[] { separator }, count, options);
        public static string[] Split(this string text, char separator, StringSplitOptions options) => text.Split(new[] { separator }, options);
        public static void Deconstruct<TKey, TValue>(this KeyValuePair<TKey, TValue> pair, out TKey key, out TValue value) { key = pair.Key; value = pair.Value; }
        public static TValue GetValueOrDefault<TKey, TValue>(this Dictionary<TKey, TValue> map, TKey key) => map.TryGetValue(key, out var value) ? value : default;
        public static bool TryPeek<T>(this Queue<T> queue, out T value) { bool any = queue.Count > 0; value = any ? queue.Peek() : default; return any; }
        // Sockets ignore a token in .NET Framework. The web servers close the connection when it is cancelled instead.
        public static Task<string> ReadLineAsync(this TextReader reader, CancellationToken token) { token.ThrowIfCancellationRequested(); return reader.ReadLineAsync(); }
        public static Task WriteAsync(this Stream stream, byte[] bytes, CancellationToken token) => stream.WriteAsync(bytes, 0, bytes.Length, token);
        public static Task<Net.Sockets.TcpClient> AcceptTcpClientAsync(this Net.Sockets.TcpListener listener, CancellationToken token) { token.ThrowIfCancellationRequested(); return listener.AcceptTcpClientAsync(); }

        extension(ArgumentNullException) {
            public static void ThrowIfNull(object value) { if (value == null) throw new ArgumentNullException(nameof(value)); }
        }
        extension(RandomNumberGenerator) {
            public static byte[] GetBytes(int count) {
                var bytes = new byte[count];
                using var generator = RandomNumberGenerator.Create();
                generator.GetBytes(bytes);
                return bytes;
            }
        }
        extension(Rfc2898DeriveBytes) {
            public static byte[] Pbkdf2(string password, byte[] salt, int iterations, HashAlgorithmName algorithm, int length) {
                using var derive = new Rfc2898DeriveBytes(password, salt, iterations, algorithm);
                return derive.GetBytes(length);
            }
        }
        extension(File) {
            // The same file handle settings as the .NET 8 method: other programs may read while the report is written.
            public static async Task WriteAllTextAsync(string path, string text, Encoding encoding) {
                using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, true);
                using var writer = new StreamWriter(stream, encoding);
                await writer.WriteAsync(text).ConfigureAwait(false);
            }
            public static Task WriteAllTextAsync(string path, string text) => WriteAllTextAsync(path, text, new UTF8Encoding(false));
            public static void Move(string from, string to, bool overwrite) {
                if (overwrite && File.Exists(to)) File.Replace(from, to, null);
                else File.Move(from, to);
            }
        }
    }
}

namespace System.Security.Cryptography {
    internal static class CryptographicOperations {
        public static bool FixedTimeEquals(byte[] left, byte[] right) {
            if (left.Length != right.Length) return false;
            int difference = 0;
            for (int i = 0; i < left.Length; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }
    }
}

namespace System.Linq {
    internal static class NetFrameworkEnumerable {
        public static IEnumerable<T> TakeLast<T>(this IEnumerable<T> source, int count) {
            var items = source as IReadOnlyList<T> ?? source.ToArray();
            for (int i = Math.Max(0, items.Count - Math.Max(0, count)); i < items.Count; i++) yield return items[i];
        }
        public static HashSet<T> ToHashSet<T>(this IEnumerable<T> source, IEqualityComparer<T> comparer) => new(source, comparer);
        public static IOrderedEnumerable<T> Order<T>(this IEnumerable<T> source) => source.OrderBy(x => x);
        public static IOrderedEnumerable<T> OrderDescending<T>(this IEnumerable<T> source) => source.OrderByDescending(x => x);
        public static T MaxBy<T, TKey>(this IEnumerable<T> source, Func<T, TKey> key) => source.OrderByDescending(key).First();
        public static T MinBy<T, TKey>(this IEnumerable<T> source, Func<T, TKey> key) => source.OrderBy(key).First();
    }
}
#endif
