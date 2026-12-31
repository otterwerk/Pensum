using System.Runtime.InteropServices;

namespace Pensum;

/// <summary>
/// The keyring through libsecret's "password" functions, which inside a Flatpak keep a file for Pensum alone. Only for
/// tokens of Pensum 0.1 and for a Linux without a Secret Service; everything else is in OtterKit's AzureTokens.
/// </summary>
internal static partial class Keyring
{
    private const string Secret = "libsecret-1.so.0", Glib = "libglib-2.0.so.0";

    [StructLayout(LayoutKind.Sequential)]
    private struct Attribute
    {
        public nint Name;
        public int Type; // 0: text
    }

    // SecretSchema of libsecret: a name, flags, up to 32 attributes and some room it keeps for itself.
    [StructLayout(LayoutKind.Sequential)]
    private struct Schema
    {
        public nint Name;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public Attribute[] Attributes;
        public int Reserved;
        public nint R1, R2, R3, R4, R5, R6, R7;
    }

    private static readonly nint Key = Marshal.StringToCoTaskMemUTF8("pensum");
    private static readonly nint Ours = Make();

    private static nint Make()
    {
        var schema = new Schema { Name = Marshal.StringToCoTaskMemUTF8("io.github.otterwerk.Pensum"), Attributes = new Attribute[32] };
        schema.Attributes[0] = new() { Name = Key };
        var at = Marshal.AllocCoTaskMem(Marshal.SizeOf<Schema>());
        Marshal.StructureToPtr(schema, at, false);
        return at;
    }

    [LibraryImport(Glib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint g_hash_table_new(nint hash, nint equal);
    [LibraryImport(Glib)] private static partial void g_hash_table_insert(nint table, nint key, nint value);
    [LibraryImport(Glib)] private static partial void g_hash_table_unref(nint table);
    [LibraryImport(Glib)] private static partial void g_error_free(nint error);
    [LibraryImport(Secret, StringMarshalling = StringMarshalling.Utf8)] private static partial int secret_password_storev_sync(nint schema, nint attributes, nint collection, string label, string password, nint cancellable, out nint error);
    [LibraryImport(Secret)] private static partial nint secret_password_lookupv_sync(nint schema, nint attributes, nint cancellable, out nint error);
    [LibraryImport(Secret)] private static partial int secret_password_clearv_sync(nint schema, nint attributes, nint cancellable, out nint error);
    [LibraryImport(Secret)] private static partial void secret_password_free(nint password);

    // Runs one call with the attributes it wants. False or null when there is no keyring to talk to.
    private static T? With<T>(string target, Func<nint, (T Result, nint Error)> call)
    {
        try
        {
            var glib = NativeLibrary.Load(Glib);
            var table = g_hash_table_new(NativeLibrary.GetExport(glib, "g_str_hash"), NativeLibrary.GetExport(glib, "g_str_equal"));
            var value = Marshal.StringToCoTaskMemUTF8(target);
            try
            {
                g_hash_table_insert(table, Key, value);
                var (result, error) = call(table);
                if (error == 0)
                    return result;
                g_error_free(error);
                return default;
            }
            finally
            {
                g_hash_table_unref(table);
                Marshal.FreeCoTaskMem(value);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return default;
        }
    }

    /// <summary>Whether something answers when asked for a token.</summary>
    public static bool Works() => With("probe", table =>
    {
        var found = secret_password_lookupv_sync(Ours, table, 0, out var error);
        if (found != 0)
            secret_password_free(found);
        return (error == 0, error);
    });

    public static string? Read(string target) => With(target, table =>
    {
        var found = secret_password_lookupv_sync(Ours, table, 0, out var error);
        if (found == 0)
            return ((string?)null, error);
        var token = Marshal.PtrToStringUTF8(found);
        secret_password_free(found);
        return (token, error);
    });

    public static bool Write(string target, string token) => With(target, table =>
    {
        var done = secret_password_storev_sync(Ours, table, 0, "Pensum (Azure DevOps)", token, 0, out var error);
        return (done != 0, error);
    });

    public static void Delete(string target) => With(target, table =>
    {
        secret_password_clearv_sync(Ours, table, 0, out var error);
        return (true, error);
    });
}
