using System.Runtime.InteropServices;
using System.Text;

namespace ClipNest.Platform.Ai;

/// <summary>Encrypts secrets (the AI API key) with Windows DPAPI: only the same Windows user can read them back.</summary>
public static unsafe partial class SecretStore
{
    private const uint CRYPTPROTECT_UI_FORBIDDEN = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public uint Size;
        public byte* Data;
    }

    [LibraryImport("crypt32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(in DataBlob input, string? description, nint entropy, nint reserved, nint prompt, uint flags, out DataBlob output);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(in DataBlob input, nint description, nint entropy, nint reserved, nint prompt, uint flags, out DataBlob output);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint mem);

    /// <summary>Base64 of the encrypted text ("" for "").</summary>
    public static string Protect(string plain)
    {
        if (plain.Length == 0) return "";
        var bytes = Encoding.UTF8.GetBytes(plain);
        fixed (byte* p = bytes)
        {
            var input = new DataBlob { Size = (uint)bytes.Length, Data = p };
            if (!CryptProtectData(in input, "ClipNest", 0, 0, 0, CRYPTPROTECT_UI_FORBIDDEN, out var output))
                throw new InvalidOperationException($"CryptProtectData failed: {Marshal.GetLastPInvokeError()}");
            try
            {
                return Convert.ToBase64String(new ReadOnlySpan<byte>(output.Data, (int)output.Size));
            }
            finally
            {
                LocalFree((nint)output.Data);
            }
        }
    }

    /// <summary>The plain text, or "" when it can't be decrypted (another user or machine).</summary>
    public static string Unprotect(string protectedBase64)
    {
        if (string.IsNullOrEmpty(protectedBase64)) return "";
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(protectedBase64);
        }
        catch (FormatException)
        {
            return "";
        }
        fixed (byte* p = bytes)
        {
            var input = new DataBlob { Size = (uint)bytes.Length, Data = p };
            if (!CryptUnprotectData(in input, 0, 0, 0, 0, CRYPTPROTECT_UI_FORBIDDEN, out var output)) return "";
            try
            {
                return Encoding.UTF8.GetString(new ReadOnlySpan<byte>(output.Data, (int)output.Size));
            }
            finally
            {
                LocalFree((nint)output.Data);
            }
        }
    }
}
