using System.IO.Compression;
using Doroti.Hosting;
using Doroti.Ui;
using OpenFontSharp.WebFont;

namespace DorotiCupertinoApp2;

internal sealed class NativeFontEntrypoint(IDorotiViewEntrypoint widgets) : IDorotiViewEntrypoint
{
    private static readonly (string File, string Family)[] Fonts =
    [
        ("SUITE-Variable.woff2", "SUITE Variable"),
        ("Galmuri11.woff2", "Galmuri11"),
        ("Galmuri11-Bold.woff2", "Galmuri11"),
    ];

    public void Bootstrap(PlatformDispatcher dispatcher) => widgets.Bootstrap(dispatcher);

    public void AttachView(DorotiView view)
    {
        var fonts = view.RequireCapability<IFontHostCapability>(DorotiCapabilityIds.GraphicsFont,
            DorotiUiInvocation.Managed("Register native comparison fonts"));
        foreach (var (file, family) in Fonts)
        {
            using var stream = typeof(NativeFontEntrypoint).Assembly.GetManifestResourceStream($"DorotiCupertinoApp2.Fonts.{file}")
                ?? throw new InvalidOperationException($"Missing bundled font '{file}'.");
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            try
            {
                if (bytes.AsSpan().StartsWith("wOF2"u8))
                    bytes = Woff2Converter.ToSfnt(bytes, DecompressBrotli);
                else if (bytes.AsSpan().StartsWith("wOFF"u8))
                    bytes = WoffFontData.Decode(bytes);
                fonts.RegisterFontAsync(bytes, family).GetAwaiter().GetResult();
            }
            catch (InvalidDataException error)
            {
                throw new InvalidDataException($"Could not load bundled font '{file}'.", error);
            }
        }
        widgets.AttachView(view);
    }

    public void DetachView(DorotiView view) => widgets.DetachView(view);

    public void Shutdown() => widgets.Shutdown();

    private static bool DecompressBrotli(byte[] compressed, Stream output)
    {
        using var input = new MemoryStream(compressed, writable: false);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        brotli.CopyTo(output);
        return true;
    }
}
