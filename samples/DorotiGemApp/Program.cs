using Doroti.Hosting;

namespace DorotiGemApp;

public sealed class Program : IDorotiApplicationStartup
{
    public void Configure(DorotiApplicationBuilder builder) =>
        builder.UseEntrypoint(App.Definition).UseView(App.ViewConfiguration);
}
