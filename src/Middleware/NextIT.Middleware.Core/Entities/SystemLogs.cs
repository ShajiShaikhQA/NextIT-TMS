namespace NextIT.Middleware.Core.Entities;

/// <summary>Application log entry (Information / Warning) from Web, Gateway or Worker. Table mw.SYS_Logs.</summary>
public class SysLog
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Level { get; set; } = "";
    public string Service { get; set; } = "";
    public string MachineName { get; set; } = "";
    public string? Source { get; set; }
    public string Message { get; set; } = "";
    public string? RequestPath { get; set; }
    public string? UserName { get; set; }
    /// <summary>All structured properties of the log event as JSON.</summary>
    public string? Properties { get; set; }
}

/// <summary>Error / Fatal log entry with exception details; admins review and resolve them. Table mw.SYS_ErrorLogs.</summary>
public class SysErrorLog
{
    public long Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Level { get; set; } = "";
    public string Service { get; set; } = "";
    public string MachineName { get; set; } = "";
    public string? Source { get; set; }
    public string Message { get; set; } = "";
    public string? ExceptionType { get; set; }
    public string? ExceptionMessage { get; set; }
    /// <summary>Full exception text (type, message, stack trace, inner exceptions).</summary>
    public string? Exception { get; set; }
    public string? RequestPath { get; set; }
    public string? UserName { get; set; }
    public string? Properties { get; set; }

    public bool IsResolved { get; set; }
    public DateTime? ResolvedUtc { get; set; }
    public string? ResolvedBy { get; set; }
    public string? ResolutionNote { get; set; }
}
