namespace CrgMonitor.Core;

/// <summary>
/// The public half of the key that signs updates. installer\new-update-key.ps1 writes it here, the private half stays with the author.
/// Programs with another key here cannot be updated, so it must never change after the first release.
/// </summary>
public static class UpdateKey
{
    public const string Public = "";
}
