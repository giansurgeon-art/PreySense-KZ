using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace PreySense.Core.Hardware;

/// <summary>Read-only access to the Acer firmware's overdrive variable for the verified panel.</summary>
internal static class LcdOverdriveUefi
{
    internal const int VerifiedPanelType = 1;
    internal const int VerifiedPanelId = 0x61;
    private const string VariableName = "ODM_PANEL_OD_PIN_SETTING";
    private const string VendorGuid = "{52454341-1111-1111-0D33-445566778899}";
    private const uint ExpectedAttributes = 7; // Nonvolatile, boot services and runtime access.
    private const uint TokenImpersonate = 0x4;
    private const uint TokenQuery = 0x8;
    private const uint TokenAdjustPrivileges = 0x20;

    internal static bool? Read()
    {
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Duplicate | TokenAccessLevels.Query);
        if (!DuplicateTokenEx(identity.AccessToken, TokenImpersonate | TokenQuery | TokenAdjustPrivileges,
                IntPtr.Zero, 2, 2, out var token)) return null;

        using (token)
        {
            if (!LookupPrivilegeValue(null, "SeSystemEnvironmentPrivilege", out Luid id)) return null;
            var privilege = new TokenPrivileges { Count = 1, Id = id, Attributes = 2 };
            if (!AdjustTokenPrivileges(token, false, in privilege, 0, IntPtr.Zero, IntPtr.Zero) ||
                Marshal.GetLastPInvokeError() != 0) return null;

            // Enable the privilege only on the temporary token used by this read.
            return WindowsIdentity.RunImpersonated(token, ReadVariable);
        }
    }

    private static bool? ReadVariable()
    {
        byte[] value = new byte[2];
        uint length = GetFirmwareEnvironmentVariableEx(VariableName, VendorGuid, value, (uint)value.Length,
            out uint attributes);
        return length == value.Length ? Decode(value, attributes) : null;
    }

    internal static bool? Decode(ReadOnlySpan<byte> value, uint attributes) =>
        attributes == ExpectedAttributes && value.Length == 2 && value[1] == VerifiedPanelId && value[0] <= 1
            ? value[0] == 1
            : null;

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges { public uint Count; public Luid Id; public uint Attributes; }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateTokenEx(SafeAccessTokenHandle existingToken, uint desiredAccess,
        IntPtr tokenAttributes, int impersonationLevel, int tokenType, out SafeAccessTokenHandle newToken);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out Luid id);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token,
        [MarshalAs(UnmanagedType.Bool)] bool disableAll, in TokenPrivileges privileges, uint bufferLength,
        IntPtr previousState, IntPtr returnLength);

    [DllImport("kernel32.dll", EntryPoint = "GetFirmwareEnvironmentVariableExW", CharSet = CharSet.Unicode,
        ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFirmwareEnvironmentVariableEx(string name, string guid,
        [Out] byte[] value, uint length, out uint attributes);
}
