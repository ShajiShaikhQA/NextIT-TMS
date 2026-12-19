using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Infrastructure.Access;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public class ZkAccessProtocolTests
{
    [Theory]
    [InlineData("07:00", "19:00", (700 << 16) | 1900)]
    [InlineData("00:00", "23:59", 2359)]
    [InlineData("", "", 0)]
    [InlineData("25:00", "26:00", 0)]
    public void Windows_are_packed_like_the_zkteco_sdk(string from, string to, int expected) =>
        Assert.Equal(expected, ZkAccessProtocol.EncodeWindow(from, to));

    [Fact]
    public void Windows_round_trip()
    {
        Assert.Equal(("07:30", "18:45"), ZkAccessProtocol.DecodeWindow(ZkAccessProtocol.EncodeWindow("07:30", "18:45")));
        Assert.Equal(("", ""), ZkAccessProtocol.DecodeWindow(0));
    }

    [Fact]
    public void Time_zone_command_has_a_window_per_weekday_and_the_holiday_rule()
    {
        var days = new List<(string, string)> { ("", ""), ("07:00", "19:00"), ("07:00", "19:00"), ("07:00", "19:00"), ("07:00", "19:00"), ("07:00", "19:00"), ("", "") };
        var cmd = ZkAccessProtocol.TimeZoneCommand(new ZkTimeZone(2, days, HolidaysApply: true));
        Assert.StartsWith("DATA UPDATE timezone TimezoneId=2\tSunTime1=0\tMonTime1=" + ((700 << 16) | 1900), cmd);
        Assert.Contains("\tSatTime1=0", cmd);
        Assert.EndsWith("\tHol1Time1=0", cmd);
        Assert.EndsWith("\tHol1Time1=2359", ZkAccessProtocol.TimeZoneCommand(new ZkTimeZone(1, days, HolidaysApply: false)));
    }

    [Fact]
    public void Rule_commands_are_recognised_and_door_commands_are_not()
    {
        Assert.True(ZkAccessProtocol.IsRuleCommand(ZkAccessProtocol.AuthorizeCommand("1001", 2, 3)));
        Assert.True(ZkAccessProtocol.IsRuleCommand(ZkAccessProtocol.ClearCommand("userauthorize")));
        Assert.True(ZkAccessProtocol.IsRuleCommand(ZkAccessProtocol.HolidayCommand(new DateOnly(2026, 12, 18))));
        Assert.True(ZkAccessProtocol.IsRuleCommand(ZkAccessProtocol.OptionsCommand(true, [new ZkDoorSettings(1, 5, 15)])));
        Assert.False(ZkAccessProtocol.IsRuleCommand(ZkAccessProtocol.OpenDoorCommand(1, 5)));
        Assert.False(ZkAccessProtocol.IsRuleCommand(ZkAccessProtocol.DoorModeCommand(1, "LockedDown")));
        Assert.False(ZkAccessProtocol.IsRuleCommand("DATA UPDATE USERINFO PIN=1"));
    }

    [Fact]
    public void Options_carry_anti_passback_and_door_times()
    {
        var cmd = ZkAccessProtocol.OptionsCommand(true, [new ZkDoorSettings(2, 7, 30), new ZkDoorSettings(1, 5, 15)]);
        Assert.Equal("SET OPTIONS AntiPassback=1,Door1Drivertime=5,Door1Detectortime=15,Door2Drivertime=7,Door2Detectortime=30", cmd);
    }

    [Fact]
    public void Rtlog_lines_are_read_and_bad_lines_counted()
    {
        var line = ZkAccessProtocol.RtLogLine(new ZkAccessEvent(new DateTime(2026, 12, 20, 8, 5, 0), "1001", 2, 0, "In", 1));
        var body = line + "\n" + "time=2026-12-20 08:06:00\tpin=0\teventaddr=1\tevent=102\tinoutstatus=2\n" + "garbage\n\n";
        var events = ZkAccessProtocol.ParseRtLog(body, out var bad);
        Assert.Equal(1, bad);
        Assert.Equal(2, events.Count);
        Assert.Equal(new ZkAccessEvent(new DateTime(2026, 12, 20, 8, 5, 0), "1001", 2, 0, "In", 1), events[0]);
        Assert.Equal("", events[1].Pin);
        Assert.Null(events[1].Direction);
        Assert.Equal(102, events[1].Event);
    }

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(23, false, false)]
    [InlineData(22, false, false)]
    [InlineData(24, false, true)]
    [InlineData(28, null, true)]
    [InlineData(102, null, true)]
    [InlineData(101, true, true)]
    [InlineData(200, null, false)]
    public void Event_codes_are_classified(int code, bool? granted, bool alarm)
    {
        Assert.Equal(granted, ZkAccessProtocol.Granted(code));
        Assert.Equal(alarm, ZkAccessProtocol.IsAlarm(code));
        Assert.False(string.IsNullOrEmpty(ZkAccessProtocol.EventName(code)));
    }

    [Theory]
    [InlineData("inBio 260", 2)]
    [InlineData("inBio460", 4)]
    [InlineData("C3-400", 4)]
    [InlineData("SpeedFace-V5L", 1)]
    [InlineData(null, 1)]
    public void Door_count_comes_from_the_model(string? model, int doors) =>
        Assert.Equal(doors, AccessRuleService.DoorCount(model));

    [Fact]
    public void Stored_days_parse_into_seven_windows()
    {
        var days = AccessRuleService.ParseDays("07:00-19:00||08:00-12:00");
        Assert.Equal(7, days.Count);
        Assert.Equal(("07:00", "19:00"), days[0]);
        Assert.Equal(("", ""), days[1]);
        Assert.Equal(("08:00", "12:00"), days[2]);
        Assert.Equal(("", ""), days[6]);
    }
}
