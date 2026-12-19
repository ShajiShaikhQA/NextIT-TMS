using System.Net.WebSockets;
using NextIT.Middleware.Infrastructure.Logging;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public class ClientDisconnectsTests
{
    [Fact]
    public void Closed_websocket_from_the_browser_is_not_an_error() =>
        Assert.True(ClientDisconnects.IsClientGone(new WebSocketException(WebSocketError.ConnectionClosedPrematurely,
            "The remote party closed the WebSocket connection without completing the close handshake.",
            new IOException("The client reset the request stream."))));

    [Fact]
    public void Reset_request_stream_is_not_an_error() =>
        Assert.True(ClientDisconnects.IsClientGone(new IOException("The client reset the request stream.")));

    [Fact]
    public void Real_errors_are_kept()
    {
        Assert.False(ClientDisconnects.IsClientGone(new InvalidOperationException("Invalid object name 'mw.SYS_AppUsers'")));
        Assert.False(ClientDisconnects.IsClientGone(new IOException("Disk full")));
        Assert.False(ClientDisconnects.IsClientGone(new WebSocketException(WebSocketError.InvalidMessageType)));
    }
}
