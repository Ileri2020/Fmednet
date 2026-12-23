namespace EEE.Components.Utility;

/// <summary>Windows-only local session fallback. Set Enabled to false to require a real account login.</summary>
public static class DesktopSessionDefaults
{
    public const bool Enabled = AppEnvironment.EnableDesktopDefaultStaffAccount;

    public static CommerceChatUser CreateStaffUser() => new()
    {
        Id = AppEnvironment.DesktopStaffId,
        Name = AppEnvironment.DesktopStaffName,
        Email = AppEnvironment.DesktopStaffEmail,
        Role = "staff",
    };
}
