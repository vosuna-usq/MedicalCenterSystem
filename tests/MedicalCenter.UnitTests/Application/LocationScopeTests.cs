using MedicalCenter.Application.Abstractions;

namespace MedicalCenter.UnitTests.Application;

public class LocationScopeTests
{
    private static readonly Guid LocationA = Guid.CreateVersion7();
    private static readonly Guid LocationB = Guid.CreateVersion7();

    [Fact]
    public void Location_scope_allows_only_its_location()
    {
        var scope = LocationScope.For(LocationA);

        Assert.True(scope.Allows(LocationA));
        Assert.False(scope.Allows(LocationB));
        Assert.Equal(LocationA.ToString(), scope.ToDatabaseSetting());
    }

    [Fact]
    public void All_scope_allows_every_location()
    {
        Assert.True(LocationScope.All.Allows(LocationA));
        Assert.Equal("all", LocationScope.All.ToDatabaseSetting());
    }

    [Fact]
    public void None_scope_fails_closed()
    {
        Assert.False(LocationScope.None.Allows(LocationA));
        Assert.Equal(string.Empty, LocationScope.None.ToDatabaseSetting());
    }
}
