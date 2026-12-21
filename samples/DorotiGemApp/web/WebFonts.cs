using Doroti.Host.Web;

namespace DorotiGemApp.Web;

// Lapidary sets all of its text in the bundled Source Serif 4, so the default
// Roboto is not fetched from fonts.gstatic.com at startup. Fallback stays on:
// glyphs Source Serif 4 lacks (for example Korean typed into a note) still
// load their Noto subset when they first appear.
public static class WebFonts
{
    public static BrowserFontFallbackOptions Options => new()
    {
        DefaultFamily = "Source Serif 4",
        LoadDefaultFontsFromCdn = false,
        Assets = [BrowserFontAsset.Embedded("Source Serif 4", typeof(global::DorotiGemApp.App).Assembly, "Gem.SourceSerif4-Regular.ttf")],
    };
}
