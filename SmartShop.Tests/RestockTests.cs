using System;
using System.IO;
using SmartShop.Devices;
using Xunit;

namespace SmartShop.Tests;

public sealed class RestockTests : IDisposable
{
    private readonly string file = Path.GetTempFileName();
    private readonly ShelfStockSensor shelf;

    public RestockTests()
    {
        File.WriteAllLines(file, new[] { "BREAD|0", "APPLE|6" });
        shelf = new ShelfStockSensor(file, file);
    }

    [Fact]
    public void EmptyBreadCanBeRefilledAndSold()
    {
        Assert.True(shelf.TryRestock("BREAD", 6, out _));
        Assert.Equal(12, shelf.TotalItems);
        Assert.Equal(6, shelf.GetInventory()["BREAD"]);
        Assert.DoesNotContain(shelf.GetRestockAlerts(),
            a => a.ItemId == "BREAD" && a.Level != "Normal");
        Assert.True(shelf.TryRemoveStock("BREAD", 1, out _));
        Assert.Contains(shelf.GetRestockAlerts(),
            a => a.ItemId == "BREAD" && a.Level == "Warning");
    }

    [Fact]
    public void ShelfAllowsExactlyOneHundredUnits()
    {
        Assert.True(shelf.TryRestock("BREAD", 94, out _));
        Assert.Equal(100, shelf.TotalItems);
    }

    [Theory]
    [InlineData("BREAD", 0)]
    [InlineData("BREAD", -1)]
    [InlineData("BREAD", 95)]
    [InlineData("UNKNOWN", 3)]
    public void InvalidRestockLeavesInventoryAlone(string id, int quantity)
    {
        Assert.False(shelf.TryRestock(id, quantity, out _));
        Assert.Equal(6, shelf.TotalItems);
    }

    public void Dispose() => File.Delete(file);
}
