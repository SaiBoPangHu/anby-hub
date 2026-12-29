namespace PhoneBox.Agent;

// Only the local settings port hosts this editor, including its static resources.
// Keep the stock panel's authentication and USB/Wi-Fi allow lists unchanged.
internal static class PanelCenter
{
    internal static void Map(WebApplication app, int port)
    {
        void Asset(string url, string resource, string type)
        {
            app.MapGet(url, (HttpContext ctx) =>
            {
                if (ctx.Connection.LocalPort != port) return Results.NotFound();
                ctx.Response.Headers.CacheControl = "no-store";
                ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
                ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
                ctx.Response.Headers["Content-Security-Policy"] =
                    "default-src 'none'; script-src 'self'; connect-src 'self'; " +
                    "img-src 'self' data:; style-src 'self' 'unsafe-inline'; " +
                    "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
                return AppPaths.Resource(resource) is { } stream
                    ? Results.Stream(stream, type) : Results.NotFound();
            });
        }
        Asset("/", "center/index.html", "text/html; charset=utf-8");
        Asset("/center/app.js", "center/app.js", "text/javascript; charset=utf-8");
        Asset("/center/design.css", "center/design.css", "text/css; charset=utf-8");
        Asset("/center/anby-panel.png", "center/anby-panel.png", "image/png");
        Asset("/a35.png", "www/a35.png", "image/png");
    }
}
