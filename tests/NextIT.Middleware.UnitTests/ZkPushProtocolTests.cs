using System.Text;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Infrastructure.Devices;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public sealed class ZkPushProtocolTests
{
    [Fact]
    public void Attlog_lines_are_parsed_and_bad_lines_counted()
    {
        var body = "1001\t2026-12-05 08:01:02\t0\t1\t0\t0\t0\n" +
                   "1002\t2026-12-05 17:30:00\t1\t15\t7\t0\t0\r\n" +
                   "\n" +
                   "broken line\n" +
                   "1003\tnot a time\t0\t1\n";
        var lines = ZkPushProtocol.ParseAttLog(body, out var bad);

        Assert.Equal(2, lines.Count);
        Assert.Equal(2, bad);
        Assert.Equal(new AttLogLine("1001", new DateTime(2026, 12, 5, 8, 1, 2), 0, 1, null), lines[0]);
        Assert.Equal("1002", lines[1].Pin);
        Assert.Equal(1, lines[1].Status);
        Assert.Equal(15, lines[1].Verify);
        Assert.Equal("7", lines[1].WorkCode);
    }

    [Fact]
    public void Count_lines_ignores_blank_lines() => Assert.Equal(2, ZkPushProtocol.CountLines("a\n\n b \n\r\n"));

    [Fact]
    public void Options_carry_stamps_and_time_zone()
    {
        var text = ZkPushProtocol.Options("SIM001", new PushOptions { AttLogStamp = "9999", TimeZoneHours = 3 });
        Assert.StartsWith("GET OPTION FROM: SIM001\n", text);
        Assert.Contains("ATTLOGStamp=9999\n", text);
        Assert.Contains("Stamp=9999\n", text);
        Assert.Contains("TimeZone=3\n", text);
        Assert.Contains("Delay=10\n", text);
    }

    [Fact]
    public void Commands_are_formatted_for_the_heartbeat_answer()
    {
        Assert.Equal("OK", ZkPushProtocol.FormatCommands([]));
        Assert.Equal("C:5:INFO\nC:6:REBOOT\n", ZkPushProtocol.FormatCommands([(5, "INFO"), (6, "REBOOT")]));
    }

    [Fact]
    public void Command_replies_with_info_data_are_parsed()
    {
        var replies = ZkPushProtocol.ParseCommandReplies(
            "ID=5&Return=0&CMD=INFO\n~DeviceName=MB460\nFWVersion=Ver 6.60\nIPAddress=192.168.1.20\nID=6&Return=-1&CMD=REBOOT\n");

        Assert.Equal(2, replies.Count);
        Assert.Equal(5, replies[0].Id);
        Assert.Equal(0, replies[0].Return);
        Assert.Equal("INFO", replies[0].Command);
        Assert.Equal("MB460", replies[0].Data["DeviceName"]);
        Assert.Equal("Ver 6.60", replies[0].Data["FWVersion"]);
        Assert.Equal(-1, replies[1].Return);
    }

    [Fact]
    public void Photo_upload_is_split_into_header_and_image()
    {
        var header = Encoding.ASCII.GetBytes("PIN=20261205080102-1001.jpg\nSN=SIM001\nsize=3\nCMD=uploadphoto\0");
        var body = header.Concat(new byte[] { 0xFF, 0xD8, 0xFF }).ToArray();

        var photo = ZkPushProtocol.ParsePhoto(body)!;
        Assert.Equal("20261205080102-1001.jpg", photo.FileName);
        Assert.Equal("SIM001", photo.Headers["SN"]);
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, photo.Image);

        var (taken, pin) = ZkPushProtocol.ParsePhotoName(photo.FileName);
        Assert.Equal(new DateTime(2026, 12, 5, 8, 1, 2), taken);
        Assert.Equal("1001", pin);
    }

    [Fact]
    public void Photo_without_header_end_is_rejected() => Assert.Null(ZkPushProtocol.ParsePhoto(Encoding.ASCII.GetBytes("PIN=x.jpg")));

    [Fact]
    public void Device_time_is_converted_with_its_time_zone()
    {
        // Qatar is UTC+3 all year.
        var utc = DeviceTime.ToUtc(new DateTime(2026, 12, 5, 8, 0, 0), "Asia/Qatar");
        Assert.Equal(new DateTime(2026, 12, 5, 5, 0, 0), utc);
        Assert.Equal(3, DeviceTime.OffsetHours("Asia/Qatar"));
    }

    [Fact]
    public void Unknown_time_zone_falls_back_to_utc()
    {
        Assert.False(DeviceTime.IsKnown("Mars/Olympus"));
        Assert.Equal(new DateTime(2026, 1, 1, 8, 0, 0), DeviceTime.ToUtc(new DateTime(2026, 1, 1, 8, 0, 0), "Mars/Olympus"));
    }
}

public sealed class ZkDeviceInfoTests
{
    [Fact]
    public void Heartbeat_info_is_parsed()
    {
        var info = ZkPushProtocol.ParseHeartbeatInfo("Ver 8.0.4.4,25,40,1234,192.168.1.201,10,7,12,18,111")!;
        Assert.Equal("Ver 8.0.4.4", info.Firmware);
        Assert.Equal(25, info.Users);
        Assert.Equal(40, info.Fingerprints);
        Assert.Equal(1234, info.Logs);
        Assert.Equal("192.168.1.201", info.IpAddress);
        Assert.Equal(18, info.Faces);
        Assert.Null(ZkPushProtocol.ParseHeartbeatInfo(""));
    }

    [Fact]
    public void Clock_is_encoded_the_zkteco_way()
    {
        // ((26*12*31 + 11*31 + 4) * 86400) + (8*60 + 30) * 60 + 15
        Assert.Equal(((26L * 12 * 31 + 11 * 31 + 4) * 86400) + (8 * 60 + 30) * 60 + 15, ZkPushProtocol.EncodeTime(new DateTime(2026, 12, 5, 8, 30, 15)));
        Assert.StartsWith("SET OPTIONS DateTime=", ZkPushProtocol.CommandFor("sync-clock", new DateTime(2026, 12, 5, 8, 30, 15)));
    }

    [Fact]
    public void Operations_map_to_commands()
    {
        var now = new DateTime(2026, 12, 5);
        Assert.Equal("CHECK", ZkPushProtocol.CommandFor("upload-new", now));
        Assert.StartsWith("DATA QUERY ATTLOG", ZkPushProtocol.CommandFor("upload-all", now));
        Assert.Equal("REBOOT", ZkPushProtocol.CommandFor("reboot", now));
        Assert.Null(ZkPushProtocol.CommandFor("format-disk", now));
        Assert.True(ZkPushProtocol.IsReadOnlyCommand("INFO"));
        Assert.False(ZkPushProtocol.IsReadOnlyCommand("REBOOT"));
    }
}

public sealed class ZkUserProtocolTests
{
    [Fact]
    public void Operlog_users_and_templates_are_parsed()
    {
        var body = "USER PIN=1001\tName=Ali Hassan\tPri=0\tPasswd=1234\tCard=998877\tGrp=1\n" +
                   "FP PIN=1001\tFID=6\tSize=8\tValid=1\tTMP=QUJDREVGR0g=\n" +
                   "FACE PIN=1001\tFID=0\tSIZE=4\tVALID=1\tTMP=RkFDRQ==\n" +
                   "BIODATA Pin=1001\tNo=0\tIndex=0\tValid=1\tType=8\tTmp=UEFMTQ==\n" +
                   "OPLOG 4\t0\t2026-12-19 10:00:00\t0\t0\t0\t0\n";
        var op = ZkPushProtocol.ParseOperLog(body);

        var u = Assert.Single(op.Users);
        Assert.Equal(new ZkUser("1001", "Ali Hassan", 0, "1234", "998877"), u);
        Assert.Equal(3, op.Templates.Count);
        Assert.Contains(op.Templates, t => t is { Type: "Finger", Index: 6, Template: "QUJDREVGR0g=" });
        Assert.Contains(op.Templates, t => t is { Type: "Face", Index: 0 });
        Assert.Contains(op.Templates, t => t is { Type: "Palm", Template: "UEFMTQ==" });
    }

    [Fact]
    public void User_commands_are_built_and_read_back()
    {
        var cmd = ZkPushProtocol.UserCommand(new ZkUser("1001", "Ali\tHassan", ZkPushProtocol.AdminPrivilege, null, "55"));
        Assert.StartsWith("DATA UPDATE USERINFO PIN=1001\tName=Ali Hassan\tPri=14\tPasswd=\tCard=55", cmd);
        Assert.Equal("1001", ZkPushProtocol.CommandPin(cmd));
        Assert.Equal("DATA DELETE USERINFO PIN=1001", ZkPushProtocol.DeleteUserCommand("1001"));
        Assert.StartsWith("DATA UPDATE FINGERTMP PIN=1001\tFID=3", ZkPushProtocol.TemplateCommand(new ZkTemplate("1001", "Finger", 3, "AAAA")));
        Assert.StartsWith("DATA UPDATE FACE PIN=1001", ZkPushProtocol.TemplateCommand(new ZkTemplate("1001", "Face", 0, "AAAA")));
        Assert.Contains("Type=8", ZkPushProtocol.TemplateCommand(new ZkTemplate("1001", "Palm", 0, "AAAA")));
        Assert.Null(ZkPushProtocol.CommandPin("REBOOT"));
    }
}
