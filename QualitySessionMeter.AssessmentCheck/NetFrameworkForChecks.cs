#if NETFRAMEWORK
// Members only the checks use; the plugin's own are in Compatibility/NetFramework.cs.
using System.Text.RegularExpressions;

internal static class NetFrameworkForChecks {
    public static string[] Split(this string text, string separator) => text.Split(new[] { separator }, StringSplitOptions.None);
    public static IEnumerable<T> Select<T>(this MatchCollection matches, Func<Match, T> selector) => matches.Cast<Match>().Select(selector);
    public static void Write(this Stream stream, byte[] bytes) => stream.Write(bytes, 0, bytes.Length);
    extension(Array) {
        public static void Fill<T>(T[] array, T value, int start, int count) { for (int i = start; i < start + count; i++) array[i] = value; }
    }
    extension(Task task) {
        public bool IsCompletedSuccessfully => task.Status == TaskStatus.RanToCompletion;
    }
}
#endif
