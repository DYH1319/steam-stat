using ElectronNET.API;
using ElectronNET.API.Entities;
using ElectronNet.Infrastructure;
using Microsoft.Extensions.Logging;

namespace ElectronNet.Hosting;

internal sealed class ElectronShellLauncher(ILogger<ElectronShellLauncher> logger) : IShellLauncher
{
    public async Task<bool> OpenExternalAsync(string url)
    {
        try
        {
            await Electron.Shell.OpenExternalAsync(url).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to open an external URL");
            return false;
        }
    }

    public async Task<bool> ShowItemInFolderAsync(string fullPath)
    {
        try
        {
            await Electron.Shell.ShowItemInFolderAsync(fullPath).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to reveal a file in the file manager");
            return false;
        }
    }
}

internal sealed class ElectronFolderPicker(IMainWindowAccessor mainWindowAccessor, ILogger<ElectronFolderPicker> logger) : IFolderPicker
{
    public async Task<string?> PickFolderAsync()
    {
        var snapshot = await mainWindowAccessor.GetSnapshotAsync().ConfigureAwait(false);
        if (snapshot.Availability != MainWindowAvailability.Available || snapshot.Window == null) return null;
        try
        {
            var result = await Electron.Dialog.ShowOpenDialogAsync(snapshot.Window, new OpenDialogOptions
            {
                Properties = [OpenDialogProperty.openDirectory, OpenDialogProperty.createDirectory]
            }).ConfigureAwait(false);
            return result is { Length: > 0 } ? result[0] : null;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to show the sync folder picker");
            return null;
        }
    }
}
