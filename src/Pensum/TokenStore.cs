using System.Runtime.InteropServices;
using System.Text;
using OtterKit.App;
using Pensum.Core;

namespace Pensum;

/// <summary>
/// The token in the Credential Manager of Windows or the keyring of Linux, never in a file. It is kept the way all
/// Otterwerk apps keep theirs, so that they can offer each other their connection.
/// </summary>
internal sealed partial class TokenStore : ITokenStore
{
    private const string App = "Pensum";
    /// <summary>For this run only, when the computer has no password store.</summary>
    private readonly Dictionary<string, string> _memory = [];
    private bool? _keeps, _shared;

    /// <summary>False on a Linux without a Secret Service, where libsecret may still keep a token for Pensum alone.</summary>
    private bool Shared => _shared ??= AzureTokens.Works();

    public bool Keeps => _keeps ??= Shared || Keyring.Works();

    public string? Read(string organization)
    {
        if (_memory.TryGetValue(organization.ToLowerInvariant(), out var known))
            return known;
        var token = Shared ? AzureTokens.Read(App, organization) : null;
        if (token is not { Length: > 0 })
        {
            token = OldRead(organization);
            // Pensum 0.1 kept it under its own name: move it over.
            if (token is { Length: > 0 } && Shared && AzureTokens.Write(App, organization, token))
                OldDelete(organization);
        }
        if (token is { Length: > 0 })
            return _memory[organization.ToLowerInvariant()] = token;
        return null;
    }

    public void Write(string organization, string token)
    {
        _memory[organization.ToLowerInvariant()] = token;
        if (Shared && AzureTokens.Write(App, organization, token))
            OldDelete(organization);
        else if (OperatingSystem.IsWindows() || !Keyring.Write(Old(organization), token))
            _keeps = false;
    }

    public void Delete(string organization)
    {
        _memory.Remove(organization.ToLowerInvariant());
        if (Shared)
            AzureTokens.Delete(App, organization);
        OldDelete(organization);
    }

    public IReadOnlyList<SavedToken> Others() => Shared ? [.. AzureTokens.All().Where(t => t.App != App)] : [];

    public string? Borrow(SavedToken other) => AzureTokens.Read(other.App, other.Organization);

    private static string Old(string organization) => "Pensum:" + organization.ToLowerInvariant();

    private static string? OldRead(string organization) => OperatingSystem.IsWindows() ? WindowsRead(Old(organization)) : Keyring.Read(Old(organization));

    private static void OldDelete(string organization)
    {
        if (OperatingSystem.IsWindows())
            CredDelete(Old(organization), 1, 0);
        else
            Keyring.Delete(Old(organization));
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
}
