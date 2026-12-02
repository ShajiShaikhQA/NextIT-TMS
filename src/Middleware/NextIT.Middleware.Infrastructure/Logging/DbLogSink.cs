using System.Text.Json;
using System.Threading.Channels;
using NextIT.Middleware.Core.Entities;
using Serilog.Core;
using Serilog.Events;

namespace NextIT.Middleware.Infrastructure.Logging;

/// <summary>
/// Serilog sink that queues log events for the database (mw.sys_logs and mw.sys_errorLogs).
/// It never blocks or throws: <see cref="DbLogWriter"/> drains the queue in the background, and
/// when the database is not ready yet (first run, server down) entries stay only in the log files.
/// </summary>
public sealed class DbLogSink : ILogEventSink
{
    public const int Capacity = 10_000;

    private readonly Channel<object> _queue = Channel.CreateBounded<object>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public string Service { get; }

    public DbLogSink(string service) => Service = service;

    internal ChannelReader<object> Reader => _queue.Reader;

    public void Emit(LogEvent e)
    {
        if (e.Level < LogEventLevel.Information || IsExcluded(e)) return;
        _queue.Writer.TryWrite(Map(e, Service, Environment.MachineName));
    }

    /// <summary>Database and EF Core messages are left out to avoid a loop (writing a log creates more logs).</summary>
    internal static bool IsExcluded(LogEvent e)
    {
        var source = Text(e, "SourceContext");
        return source is not null &&
               (source.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
                source.StartsWith(typeof(DbLogWriter).FullName!, StringComparison.Ordinal));
    }

    /// <summary>Error and Fatal become <see cref="SysErrorLog"/>; Information and Warning become <see cref="SysLog"/>.</summary>
    public static object Map(LogEvent e, string service, string machine)
    {
        var message = Trim(e.RenderMessage(), 4000)!;
        var source = Trim(Text(e, "SourceContext"), 256);
        var path = Trim(Text(e, "RequestPath"), 400);
        var user = Trim(Text(e, "UserName"), 64);
        var props = Properties(e);

        if (e.Level >= LogEventLevel.Error)
        {
            var ex = e.Exception;
            return new SysErrorLog
            {
                TimestampUtc = e.Timestamp.UtcDateTime, Level = e.Level.ToString(), Service = service, MachineName = machine,
                Source = source, Message = message, RequestPath = path, UserName = user, Properties = props,
                ExceptionType = Trim(ex?.GetType().FullName, 256),
                ExceptionMessage = Trim(ex?.Message, 2000),
                Exception = ex?.ToString()
            };
        }

        return new SysLog
        {
            TimestampUtc = e.Timestamp.UtcDateTime, Level = e.Level.ToString(), Service = service, MachineName = machine,
            Source = source, Message = message, RequestPath = path, UserName = user, Properties = props
        };
    }

    private static string? Text(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var v) && v is ScalarValue { Value: { } o } ? o.ToString() : null;

    private static string? Properties(LogEvent e)
    {
        if (e.Properties.Count == 0) return null;
        var dict = e.Properties
            .Where(p => p.Key is not ("SourceContext" or "Service" or "MachineName"))
            .ToDictionary(p => p.Key, p => p.Value is ScalarValue { Value: var o } ? o?.ToString() : p.Value.ToString());
        return dict.Count == 0 ? null : JsonSerializer.Serialize(dict);
    }

    private static string? Trim(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
