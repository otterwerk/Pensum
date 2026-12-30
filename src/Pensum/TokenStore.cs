using System.Runtime.InteropServices;
using System.Text;
using Pensum.Core;

namespace Pensum;

/// <summary>The token in the Credential Manager of Windows or, through libsecret, in the keyring of Linux. Never in a file.</summary>
internal sealed partial class TokenStore : ITokenStore
{
    private static string Target(string organization) => "Pensum:" + organization.ToLowerInvariant();
    /// <summary>For this run only, when the computer has no password store.</summary>
    private readonly Dictionary<string, string> _memory = [];
    private bool? _keeps;

    public bool Keeps => _keeps ??= OperatingSystem.IsWindows() || Keyring.Works();

    public string? Read(string organization)
    {
        var target = Target(organization);
        if (_memory.TryGetValue(target, out var known))
            return known;
        var token = OperatingSystem.IsWindows() ? WindowsRead(target) : Keyring.Read(target);
        if (token is { Length: > 0 })
            return _memory[target] = token;
        return null;
    }

    public void Write(string organization, string token)
    {
        var target = Target(organization);
        _memory[target] = token;
        if (OperatingSystem.IsWindows())
            WindowsWrite(target, token);
        else if (!Keyring.Write(target, token))
            _keeps = false;
    }

    public void Delete(string organization)
    {
        var target = Target(organization);
        _memory.Remove(target);
        if (OperatingSystem.IsWindows())
            CredDelete(target, 1, 0);
        else
            Keyring.Delete(target);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public uint Flags, Type;
        public nint TargetName, Comment;
        public long LastWritten;
        public uint BlobSize;
        public nint Blob;
        public uint Persist, AttributeCount;
        public nint Attributes, TargetAlias, UserName;
    }

    [LibraryImport("advapi32", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredRead(string target, uint type, uint flags, out nint credential);
    [LibraryImport("advapi32", EntryPoint = "CredWriteW")]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredWrite(in Credential credential, uint flags);
    [LibraryImport("advapi32", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CredDelete(string target, uint type, uint flags);
    [LibraryImport("advapi32")] private static partial void CredFree(nint buffer);

    private static string? WindowsRead(string target)
    {
        if (!CredRead(target, 1, 0, out var pointer))
            return null;
        try
        {
            var found = Marshal.PtrToStructure<Credential>(pointer);
            var bytes = new byte[found.BlobSize];
            Marshal.Copy(found.Blob, bytes, 0, bytes.Length);
            return Encoding.Unicode.GetString(bytes);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    private static void WindowsWrite(string target, string token)
    {
        var bytes = Encoding.Unicode.GetBytes(token);
        var name = Marshal.StringToCoTaskMemUni(target);
        var blob = Marshal.AllocCoTaskMem(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            // Generic, kept on this computer
            CredWrite(new() { Type = 1, TargetName = name, UserName = name, Blob = blob, BlobSize = (uint)bytes.Length, Persist = 2 }, 0);
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
            Marshal.FreeCoTaskMem(blob);
        }
    }
}
