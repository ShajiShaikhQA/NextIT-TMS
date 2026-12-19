using NextIT.Middleware.Infrastructure.Simulator;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public sealed class SimulatorPhotosTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nextit-photos-").FullName;

    public SimulatorPhotosTests()
    {
        File.WriteAllBytes(Path.Combine(_dir, "b.jpg"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_dir, "a.PNG"), [1]);
        File.WriteAllBytes(Path.Combine(_dir, "notes.txt"), [1]);
        File.WriteAllBytes(Path.Combine(_dir, "empty.jpg"), []);
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllBytes(Path.Combine(_dir, "sub", "c.jpg"), [1]);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Lists_only_images_in_the_folder_itself() =>
        Assert.Equal(["a.PNG", "b.jpg"], SimulatorPhotos.List(_dir));

    [Fact]
    public void Missing_or_unset_folder_lists_nothing()
    {
        Assert.Empty(SimulatorPhotos.List(null));
        Assert.Empty(SimulatorPhotos.List(Path.Combine(_dir, "nope")));
    }

    [Fact]
    public void Finds_a_listed_photo_with_its_type()
    {
        var p = SimulatorPhotos.Find(_dir, "b.jpg");
        Assert.NotNull(p);
        Assert.Equal("image/jpeg", p.Value.ContentType);
    }

    [Theory]
    [InlineData("../b.jpg")]
    [InlineData("sub/c.jpg")]
    [InlineData("notes.txt")]
    [InlineData("empty.jpg")]
    [InlineData("missing.jpg")]
    [InlineData("")]
    public void Refuses_anything_else(string name) => Assert.Null(SimulatorPhotos.Find(_dir, name));

    [Theory]
    [InlineData("  \"C:\\Photos\\People\\\" ", "C:\\Photos\\People")]
    [InlineData("C:\\", "C:\\")]
    [InlineData("   ", null)]
    public void Cleans_typed_paths(string typed, string? expected) => Assert.Equal(expected, SimulatorPhotos.Clean(typed));
}
