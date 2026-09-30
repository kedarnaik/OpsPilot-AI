using WarehouseOps.Web.Data;
using WarehouseOps.Web.Transport;

namespace WarehouseOps.Tests;

public class DemoTransportAdapterTests
{
    private readonly DemoTransportAdapter _sut = new();

    [Fact]
    public async Task Status_IsExplicitlyLabelledDemoMode()
    {
        var s = await _sut.GetStatusAsync(CancellationToken.None);
        Assert.Equal(AdapterMode.Demo, s.Mode);
        Assert.Equal("DEMO MODE", s.Label);
        Assert.Contains("Not connected to openTCS", s.Detail);
    }

    [Fact]
    public async Task Vehicles_AreDeterministicAndMatchSeededEquipment()
    {
        var a = await _sut.GetVehiclesAsync(CancellationToken.None);
        var b = await _sut.GetVehiclesAsync(CancellationToken.None);
        Assert.Equal(a, b);
        Assert.Equal(DbSeeder.DemoEquipmentIds, a.Select(v => v.VehicleId));
        Assert.All(a, v => Assert.Equal(DemoTransportAdapter.SourceName, v.Source));
    }

    [Fact]
    public async Task Orders_AreLabelledWithDemoSource()
    {
        var orders = await _sut.GetTransportOrdersAsync(CancellationToken.None);
        Assert.NotEmpty(orders);
        Assert.All(orders, o => Assert.Equal(DemoTransportAdapter.SourceName, o.Source));
    }

    [Fact]
    public void Locations_CoverTheSchematicAreas()
    {
        Assert.Equal(7, _sut.Locations.Count);
        Assert.Contains(_sut.Locations, l => l.Name == "Charging");
    }
}
