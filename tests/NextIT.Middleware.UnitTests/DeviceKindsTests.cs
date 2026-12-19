using NextIT.Middleware.Core.Devices;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public class DeviceKindsTests
{
    [Theory]
    [InlineData("Attendance", "In", "In")]
    [InlineData("Attendance", "Out", "Out")]
    [InlineData("Attendance", "InOut", "InOut")]
    [InlineData("Enroll", "In", "Enroll")]
    [InlineData("Access", "Out", "Access")]
    [InlineData(null, null, "InOut")]
    public void Kind_comes_from_type_and_direction(string? type, string? direction, string kind) =>
        Assert.Equal(kind, DeviceKinds.Of(type, direction));

    [Theory]
    [InlineData("In", null, "Attendance", "In")]
    [InlineData("Out", null, "Attendance", "Out")]
    [InlineData("InOut", null, "Attendance", "InOut")]
    [InlineData("Enroll", "Out", "Enroll", "InOut")]
    [InlineData("Access", "Out", "Access", "Out")]
    [InlineData("Access", "bad", "Access", "InOut")]
    public void Kind_splits_into_stored_values(string kind, string? readers, string type, string direction) =>
        Assert.Equal((type, direction), DeviceKinds.Split(kind, readers));

    [Fact]
    public void Labels_match_the_list()
    {
        Assert.Equal(["In", "Out", "In/Out", "Enroll", "Access Control"], DeviceKinds.All.Select(k => k.Label));
        Assert.Equal("Access Control", DeviceKinds.LabelOf("Access", "In"));
        Assert.True(DeviceKinds.IsValid("Enroll"));
        Assert.False(DeviceKinds.IsValid("Attendance"));
    }
}
