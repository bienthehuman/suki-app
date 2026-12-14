using Warehouse.Core.Platform;
using Warehouse.Core.Settings;

namespace Warehouse.Core.Tests.Settings;

public sealed class ServerAddressTests
{
    [Theory]
    [InlineData("https://suki.example.com", "https://suki.example.com/")]
    [InlineData("suki.example.com", "https://suki.example.com/")]
    [InlineData("  http://10.0.2.2:8280/  ", "http://10.0.2.2:8280/")]
    [InlineData("https://name-8280.app.github.dev/api/v1", "https://name-8280.app.github.dev/")]
    [InlineData("http://localhost:8280/api/v1/", "http://localhost:8280/")]
    public void Accepts_what_people_type(string typed, string expected)
    {
        Assert.True(ServerAddress.TryParse(typed, out var address, out _));
        Assert.Equal(expected, address.ToString());
    }

    [Theory]
    [InlineData("", "Enter the server address.")]
    [InlineData("ftp://suki.example.com", "Use an address that starts with https:// or http://.")]
    [InlineData("https://suki.example.com/orders", "Enter just the server, without a path. For example https://suki.example.com.")]
    [InlineData("https://suki.example.com?x=1", "Enter just the server, without a path. For example https://suki.example.com.")]
    [InlineData("https://", "That isn't a web address. Try one like https://suki.example.com.")]
    public void Says_what_is_wrong(string typed, string error)
    {
        Assert.False(ServerAddress.TryParse(typed, out _, out var actual));
        Assert.Equal(error, actual);
    }

    [Fact]
    public void Device_names_are_the_model_and_the_start_of_the_install_id()
    {
        Assert.Equal("Pixel 8 (3f9a0c1e)", DeviceName.For("Pixel 8", "3f9a0c1e5b7d4e2a"));
        Assert.Equal("Device (3f9a0c1e)", DeviceName.For("  ", "3f9a0c1e5b7d4e2a"));
        Assert.Equal(DeviceName.MaxLength, DeviceName.For(new string('x', 300), "3f9a0c1e5b7d").Length);
    }
}
