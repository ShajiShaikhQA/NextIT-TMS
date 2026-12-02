using NextIT.Middleware.Core.Entities;

namespace NextIT.Middleware.Web.Models;

/// <summary>Filters shared by the Error logs and System logs pages (query string).</summary>
public sealed class LogFilter
{
    public string? Service { get; set; }
    public string? Level { get; set; }
    /// <summary>Errors only: open (default), resolved, all.</summary>
    public string Status { get; set; } = "open";
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
}

public sealed class ErrorLogListViewModel
{
    public LogFilter Filter { get; set; } = new();
    public List<SysErrorLog> Items { get; set; } = [];
    public int Total { get; set; }
    public int OpenCount { get; set; }
    public int PageSize { get; set; }
    public List<string> Services { get; set; } = [];
}

public sealed class SystemLogListViewModel
{
    public LogFilter Filter { get; set; } = new();
    public List<SysLog> Items { get; set; } = [];
    public int Total { get; set; }
    public int PageSize { get; set; }
    public List<string> Services { get; set; } = [];
}
