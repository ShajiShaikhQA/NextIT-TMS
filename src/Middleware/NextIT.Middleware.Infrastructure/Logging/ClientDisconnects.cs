using System.Net.WebSockets;
using Serilog.Events;

namespace NextIT.Middleware.Infrastructure.Logging;

/// <summary>
/// A browser tab that closes or reloads while a request or WebSocket is open (for example Visual Studio's browser refresh)
/// makes ASP.NET Core log "unhandled exception". Nothing is wrong with Bridge, so these are not logged as errors.
/// </summary>
public static class ClientDisconnects
{
    public static bool IsNoise(LogEvent e) => e.Exception is { } ex && IsClientGone(ex);

    public static bool IsClientGone(Exception ex)
    {
        for (var x = ex; x is not null; x = x.InnerException)
        {
            if (x is WebSocketException { WebSocketErrorCode: WebSocketError.ConnectionClosedPrematurely }) return true;
            // Kestrel: "The client reset the request stream." (HTTP/2) and ConnectionResetException / ConnectionAbortedException.
            if (x is IOException && (x.Message.Contains("client reset", StringComparison.OrdinalIgnoreCase)
                                     || x.GetType().Name is "ConnectionResetException" or "ConnectionAbortedException")) return true;
        }
        return false;
    }
}
