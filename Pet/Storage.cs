using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace AnbyPet
{
    internal sealed class LocalStore
    {
        internal readonly string Folder;
        internal string Error { get; private set; }

        internal LocalStore(string exe)
        {
            Folder = Path.Combine(AppContext.BaseDirectory, "Data", "Pet");
        }

        private static string Cache => Path.Combine(AppContext.BaseDirectory, "LocalCache", "Pet");
        private string Parent(string name) => name.StartsWith("antigravity-", StringComparison.Ordinal) ? Cache : Folder;

        internal string CheckedDirectory(bool create, params string[] children)
        {
            bool runtime = children.Length > 0 && (children[0] == "codex-query" ||
                (children.Length > 1 && children[0] == "agy" && children[1] == "run"));
            return Check(runtime ? Cache : Folder, create, children);
        }

        private static string Check(string directory, bool create, params string[] children)
        {
            for (int i = 0; ; i++)
            {
                if (create) Directory.CreateDirectory(directory);
                var attributes = File.GetAttributes(directory);
                if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new IOException("The data directory is a reparse point or is not a directory.");
                if (i == children.Length) return directory;
                directory = Path.Combine(directory, children[i]);
            }
        }

        internal string Read(string name)
        {
            try
            {
                var parent = Parent(name);
                var path = Path.Combine(parent, name);
                if (!File.Exists(path)) return null;
                if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > 128 * 1024) return null;
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                        return reader.ReadToEnd();
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        internal bool Write(string name, string value)
        {
            string temporary = null;
            try
            {
                var parent = Check(Parent(name), true);
                var target = Path.Combine(parent, name);
                temporary = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".tmp");
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(value);
                if (!MoveFileEx(temporary, target, 1))
                    throw new IOException("Unable to replace settings or cache.");
                Error = null;
                return true;
            }
            catch (IOException) { Error = "同名数据目录不可写"; }
            catch (UnauthorizedAccessException) { Error = "同名数据目录不可写"; }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            return false;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileEx(string current, string target, int flags);
    }

    internal static class Json
    {
        internal static IDictionary<string, object> Object(object value)
        {
            return value as IDictionary<string, object>;
        }

        internal static IDictionary<string, object> Parse(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 4 * 1024 * 1024) return null;
            try
            {
                using var document = JsonDocument.Parse(value);
                return Object(Unpack(document.RootElement));
            }
            catch (JsonException) { return null; }
        }

        private static object Unpack(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Array:
                    var array = new object[value.GetArrayLength()];
                    int index = 0;
                    foreach (var entry in value.EnumerateArray()) array[index++] = Unpack(entry);
                    return array;
                case JsonValueKind.Object:
                    var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (var field in value.EnumerateObject()) fields[field.Name] = Unpack(field.Value);
                    return fields;
                case JsonValueKind.Number:
                    if (value.TryGetInt32(out int small)) return small;
                    if (value.TryGetInt64(out long whole)) return whole;
                    return value.GetDouble();
                case JsonValueKind.String: return value.GetString();
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                default: return null;
            }
        }

        internal static string Serialize(object value) => JsonSerializer.Serialize(value);

        internal static object Value(IDictionary<string, object> obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key, out value) ? value : null;
        }

        internal static string Text(IDictionary<string, object> obj, string key)
        {
            return Value(obj, key) as string;
        }

        internal static double? Number(IDictionary<string, object> obj, string key)
        {
            var value = Value(obj, key);
            if (!(value is int || value is long || value is double || value is decimal)) return null;
            double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return double.IsNaN(number) || double.IsInfinity(number) ? (double?)null : number;
        }

        internal static bool Flag(IDictionary<string, object> obj, string key, bool fallback = false)
        {
            var value = Value(obj, key);
            return value is bool ? (bool)value : fallback;
        }
    }
}
