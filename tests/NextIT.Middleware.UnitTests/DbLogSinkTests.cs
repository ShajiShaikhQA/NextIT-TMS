using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Logging;
using Serilog.Events;
using Serilog.Parsing;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public sealed class DbLogSinkTests
{
    private static LogEvent Event(LogEventLevel level, Exception? ex = null, string source = "NextIT.Test") =>
        new(DateTimeOffset.UtcNow, level, ex, new MessageTemplateParser().Parse("Hello {Name}"),
            [new LogEventProperty("Name", new ScalarValue("World")), new LogEventProperty("SourceContext", new ScalarValue(source))]);

    [Theory]
    [InlineData(LogEventLevel.Information)]
    [InlineData(LogEventLevel.Warning)]
    public void Information_and_warning_go_to_sys_logs(LogEventLevel level)
    {
        var row = Assert.IsType<SysLog>(DbLogSink.Map(Event(level), "Web", "PC1"));
        Assert.Equal("Hello \"World\"", row.Message);
        Assert.Equal("Web", row.Service);
        Assert.Equal("NextIT.Test", row.Source);
    }

    [Theory]
    [InlineData(LogEventLevel.Error)]
    [InlineData(LogEventLevel.Fatal)]
    public void Error_and_fatal_go_to_sys_errorLogs_with_exception(LogEventLevel level)
    {
        var row = Assert.IsType<SysErrorLog>(DbLogSink.Map(Event(level, new InvalidOperationException("boom")), "Gateway", "PC1"));
        Assert.Equal("System.InvalidOperationException", row.ExceptionType);
        Assert.Equal("boom", row.ExceptionMessage);
        Assert.False(row.IsResolved);
    }

    [Fact]
    public void Entity_framework_messages_are_not_written_to_the_database() =>
        Assert.True(DbLogSink.IsExcluded(Event(LogEventLevel.Error, source: "Microsoft.EntityFrameworkCore.Database.Command")));
}
