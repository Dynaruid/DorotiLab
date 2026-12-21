using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Doroti.DeployHelper;

public interface IWebPreviewServer
{
    Task RunAsync(string webRoot, int port, bool isolated, bool launchBrowser, CancellationToken ct);
}

/// <summary>
/// The deployment cache rule shared with the tunnel nginx configuration and the
/// Web test server (packages/platforms/web/tests/serve-publish.mjs).
/// </summary>
public static class WebCachePolicy
{
    public const string Immutable = "public, max-age=31536000, immutable";
    // SDK boot assets carry a 10-character content fingerprint and are checked
    // with SRI, so one URL never names different bytes.
    private static readonly Regex FingerprintedRuntimeAsset = new(
        @"^(?:runtimes/[^/]+/)?_framework/(?:[^/]+/)*[^/]*\.[a-z0-9]{10}\.[^/]+$", RegexOptions.CultureInvariant);
    private static readonly Regex RuntimeProfile = new(@"(?:^|/)doroti\.runtime-profile\.json$", RegexOptions.CultureInvariant);

    /// <param name="relative">Path below the deployment root without a leading slash.</param>
    public static string CacheControl(string relative) =>
        FingerprintedRuntimeAsset.IsMatch(relative) ? Immutable : RuntimeProfile.IsMatch(relative) ? "no-store" : "no-cache";

    public static (string Name, string Suffix)? SelectEncoding(string acceptEncoding, Func<string, bool> companionExists)
    {
        var accepted = acceptEncoding.Split(',').Select(value => value.Split(';')).Where(parts =>
                parts.Skip(1).All(parameter => !Regex.IsMatch(parameter.Trim(), @"^q\s*=\s*0(?:\.0*)?$", RegexOptions.CultureInvariant)))
            .Select(parts => parts[0].Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, suffix) in new[] { ("br", ".br"), ("gzip", ".gz") })
            if (accepted.Contains(name) && companionExists(suffix)) return (name, suffix);
        return null;
    }
}

public sealed class WebPreviewServer(IUserInterface ui) : IWebPreviewServer
{
    private const string OriginalContentType = "doroti.original-content-type";

    public async Task RunAsync(string webRoot, int port, bool isolated, bool launchBrowser, CancellationToken ct)
    {
        var root = Path.GetFullPath(webRoot);
        if (!File.Exists(Path.Combine(root, "index.html"))) throw new DeployException($"Published index.html not found in {root}.");
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [], ContentRootPath = root, WebRootPath = root, EnvironmentName = Environments.Production,
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Listen(IPAddress.Loopback, port);
        });
        await using var app = builder.Build();
        var contentTypes = new FileExtensionContentTypeProvider();
        contentTypes.Mappings[".wasm"] = "application/wasm";
        contentTypes.Mappings[".mjs"] = "text/javascript";
        app.Use(async (context, next) =>
        {
            if (isolated)
            {
                context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
                context.Response.Headers["Cross-Origin-Embedder-Policy"] = "require-corp";
                context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            }
            var relative = context.Request.Path.Value?.TrimStart('/') ?? "";
            context.Response.Headers.CacheControl = WebCachePolicy.CacheControl(relative);
            // Serve the publish's .br/.gz companion under the original URL.
            // StaticFiles still supplies the companion's ETag/Last-Modified and 304s.
            if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) && Path.HasExtension(relative))
            {
                var file = Path.GetFullPath(Path.Combine(root, relative));
                if (file.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(file))
                {
                    context.Response.Headers.Vary = "Accept-Encoding";
                    var encoding = WebCachePolicy.SelectEncoding(context.Request.Headers.AcceptEncoding.ToString(), suffix => File.Exists(file + suffix));
                    if (encoding is { } selected)
                    {
                        context.Items[OriginalContentType] = contentTypes.TryGetContentType(file, out var type) ? type : "application/octet-stream";
                        context.Request.Path = new PathString(context.Request.Path.Value + selected.Suffix);
                        context.Response.Headers.ContentEncoding = selected.Name;
                    }
                }
            }
            await next(context);
        });
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions
        {
            ContentTypeProvider = contentTypes, ServeUnknownFileTypes = true, DefaultContentType = "application/octet-stream",
            OnPrepareResponse = response =>
            {
                if (response.Context.Items[OriginalContentType] is string type) response.Context.Response.ContentType = type;
            },
        });
        app.Run(async context =>
        {
            var path = context.Request.Path;
            // Missing runtime files must stay 404, including extensionless paths.
            if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
                !Path.HasExtension(path.Value) && !path.StartsWithSegments("/_framework") &&
                !path.StartsWithSegments("/_content") && !path.StartsWithSegments("/runtimes"))
            {
                context.Response.ContentType = "text/html";
                await context.Response.SendFileAsync(Path.Combine(root, "index.html"), context.RequestAborted);
            }
            else context.Response.StatusCode = StatusCodes.Status404NotFound;
        });
        await app.StartAsync(ct);
        var address = app.Urls.Single();
        ui.WriteLine($"\nPreview URL: {address}/\nServing published files: {root}\nPress Ctrl+C to stop the server and exit deploy-helper.");
        if (launchBrowser)
        {
            try { Process.Start(new ProcessStartInfo(address + "/") { UseShellExecute = true })?.Dispose(); }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException)
            {
                ui.WriteLine($"Could not open the browser: {error.Message}\nOpen the preview URL manually.");
            }
        }
        // The helper owns this in-process server and awaits its entire lifetime.
        // No detached server or build output is used after shutdown.
        await app.WaitForShutdownAsync(ct);
        ui.WriteLine("Preview server stopped.");
    }
}
