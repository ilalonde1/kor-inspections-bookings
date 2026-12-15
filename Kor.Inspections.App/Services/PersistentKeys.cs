using Microsoft.AspNetCore.DataProtection;

namespace Kor.Inspections.App.Services
{
    /// <summary>
    /// Keeps the keys behind form tokens and sign-in cookies on disk, so a restart does not
    /// refuse booking forms already open or sign staff out. The live app pool has no user
    /// profile, so without this ASP.NET Core holds the keys in memory only.
    /// </summary>
    public static class PersistentKeys
    {
        public const string FolderSetting = "DataProtection:KeyFolder";

        /// <summary>
        /// Uses the folder named in configuration; does nothing when none is set (development).
        /// The folder must exist and be writable by the app pool account, outside the site folder
        /// (a deploy clears that).
        /// </summary>
        public static void AddPersistentKeys(this IServiceCollection services, IConfiguration configuration)
        {
            var folder = configuration[FolderSetting];
            if (string.IsNullOrWhiteSpace(folder))
                return;

            var keys = services.AddDataProtection()
                .SetApplicationName("Kor.Inspections.App")
                .PersistKeysToFileSystem(new DirectoryInfo(folder));

            // Machine scope: the app pool account has no profile to hold a user-scoped key.
            // The folder's permissions are what keep other accounts out.
            if (OperatingSystem.IsWindows())
                keys.ProtectKeysWithDpapi(protectToLocalMachine: true);
        }
    }
}
