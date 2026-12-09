using Doroti.Hosting;
using Doroti.Plugins;
using Doroti.Ui;

using var host = new DorotiViewCapabilities("no-file-picker");
using var context = new DorotiPluginContext(host);
var client = new NativeFeatures(new Messages(context));
var capabilities = await client.GetCapabilitiesAsync();
await using var selection = await client.PickFilesAsync();
if (capabilities.FilePicker || selection.Status != FilePickStatus.unsupported || selection.Files.Count != 0)
    throw new InvalidOperationException("A host without a picker must report unsupported.");
Console.WriteLine("File picker unavailable, pick returned unsupported with no file grants.");

sealed class Messages(DorotiPluginContext context) : IPlatformMessageHostCapability
{
    private readonly NativeFeaturesHandler _handler = new();
    public ValueTask<ReadOnlyMemory<byte>?> SendAsync(string channel, ReadOnlyMemory<byte>? data,
        CancellationToken cancellationToken = default) =>
        _handler.HandleAsync(context, channel, "json", data, cancellationToken);
    public void SetMessageHandler(string channel, PlatformMessageHandler? handler) => throw new NotSupportedException();
}
