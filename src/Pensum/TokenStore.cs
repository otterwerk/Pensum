using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Pensum.Core;

namespace Pensum;

/// <summary>The token in the Credential Manager of Windows or, through secret-tool, in the keyring of Linux. Never in a file.</summary>
internal sealed partial class TokenStore : ITokenStore
{
    private static string Target(string organization) => "Pensum:" + organization.ToLowerInvariant();
    /// <summary>For this run only, when the computer has no password store.</summary>
    private readonly Dictionary<string, string> _memory = [];

    public bool Keeps { get; } = OperatingSystem.IsWindows() || Tool("lookup", "pensum", "probe") is not null;

    public string? Read(string organization)
    {
        if (_memory.TryGetValue(Target(organization), out var known))
            return known;
        var token = OperatingSystem.IsWindows() ? WindowsRead(Target(organization))
            : Tool("lookup", "pensum", Target(organization)) is { Code: 0 } r ? r.Out : null;
        if (token is { Length: > 0 })
            return _memory[Target(organization)] = token;
        return null;
    }

    public void Write(string organization, string token)
    {
        _memory[Target(organization)] = token;
        if (OperatingSystem.IsWindows())
            WindowsWrite(Target(organization), token);
        else
            Put(token, "store", "--label=Pensum (Azure DevOps)", "pensum", Target(organization));
    }

    public void Delete(string organization)
    {
        _memory.Remove(Target(organization));
        if (OperatingSystem.IsWindows())
            CredDelete(Target(organization), 1, 0);
        else
            Tool("clear", "pensum", Target(organization));
    }

    private static (int Code, string Out)? Tool(params string[] arguments) => Run(null, arguments);
    private static void Put(string input, params string[] arguments) => Run(input, arguments);

    // The token goes in through standard input, so it shows up in no list of processes.
    private static (int Code, string Out)? Run(string? input, string[] arguments)
    {
        var start = new ProcessStartInfo("secret-tool") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var a in arguments)
            start.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(start)!;
            process.StandardInput.Write(input);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            // A locked keyring asks for its password, which takes a while.
            if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
            {
                process.Kill();
                return null;
            }
            return (process.ExitCode, output.Result.TrimEnd('\n'));
        }
        catch (Win32Exception)
        {
            return null;
        }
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
