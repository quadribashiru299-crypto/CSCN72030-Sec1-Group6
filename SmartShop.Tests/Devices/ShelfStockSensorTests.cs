using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using Xunit;

namespace SmartShop.Tests.Devices
{
    public class ShelfStockSensorTests
    {
        private static TempDataFile LoopFile(params string[] values)
        {
            var lines = new string[values.Length];

            for (int i = 0; i < values.Length; i++)
            {
                lines[i] = $"{values[i]}";
            }

            return new TempDataFile(lines);
        }

        private static double Reading(Sensor sensor) => sensor.Value ?? double.NaN;

        [Fact]
        public void StartingInventory_PublishesTheSumOfAllItems()
        {
            using var items = new TempDataFile("MILK-1L|30", "BREAD|22");
            var sensor = new ShelfStockSensor(items.Path);

            Assert.True(sensor.HasItemInventory);
            Assert.Equal(52, sensor.TotalItems);
            Assert.Equal(52, Reading(sensor));
            Assert.Equal("count", sensor.Unit);
            Assert.Equal(DeviceStatus.Normal, sensor.Status);
            Assert.True(sensor.IsDataAvailable);
        }

        [Fact]
        public void Polling_NeverChangesTheCount()
        {
            using var items = new TempDataFile("MILK-1L|30", "BREAD|22");
            var sensor = new ShelfStockSensor(items.Path);

            for (int i = 0; i < 50; i++)
            {
                sensor.ReadData();
                sensor.GetTelemetry();
            }

            Assert.Equal(52, Reading(sensor));
            Assert.Equal(52, sensor.TotalItems);
        }

        [Fact]
        public void EditingTheStartingFileLater_DoesNotChangeTheCount()
        {
            using var items = new TempDataFile("MILK-1L|30");
            var sensor = new ShelfStockSensor(items.Path);

            File.WriteAllLines(items.Path, new[] { "MILK-1L|3" });
            sensor.ReadData();

            Assert.Equal(30, Reading(sensor));
        }

        [Fact]
        public void TryRemoveStock_DecreasesThePublishedTotal()
        {
            using var items = new TempDataFile("MILK-1L|30", "BREAD|22");
            var sensor = new ShelfStockSensor(items.Path);

            bool removed = sensor.TryRemoveStock("MILK-1L", 4, out string? error);

            Assert.True(removed);
            Assert.Null(error);
            Assert.Equal(48, Reading(sensor));
            Assert.Equal(48, sensor.TotalItems);
            Assert.True(sensor.IsDataAvailable);
        }

        [Fact]
        public void TelemetryAfterASale_CarriesTheNewCount()
        {
            using var items = new TempDataFile("MILK-1L|30");
            var sensor = new ShelfStockSensor(items.Path);

            sensor.TryRemoveStock("MILK-1L", 4, out _);
            TelemetryPayload telemetry = sensor.GetTelemetry();

            Assert.Equal(26, telemetry.Value);
            Assert.Equal(sensor.DeviceId, telemetry.DeviceId);
        }

        [Fact]
        public void TryRemoveStock_DroppingBelowWarningThreshold_SetsWarning()
        {
            using var items = new TempDataFile("MILK-1L|25");
            var sensor = new ShelfStockSensor(items.Path);

            sensor.TryRemoveStock("MILK-1L", 6, out _);

            Assert.Equal(19, Reading(sensor));
            Assert.Equal(DeviceStatus.Warning, sensor.Status);
        }

        [Fact]
        public void TryRemoveStock_DroppingBelowCriticalThreshold_SetsCritical()
        {
            using var items = new TempDataFile("MILK-1L|12");
            var sensor = new ShelfStockSensor(items.Path);

            sensor.TryRemoveStock("MILK-1L", 5, out _);

            Assert.Equal(7, Reading(sensor));
            Assert.Equal(DeviceStatus.Critical, sensor.Status);
        }

        [Fact]
        public void TryRemoveStock_UnknownItem_ReturnsFalseWithMessage()
        {
            using var items = new TempDataFile("MILK-1L|30");
            var sensor = new ShelfStockSensor(items.Path);

            bool removed = sensor.TryRemoveStock("BREAD", 1, out string? error);

            Assert.False(removed);
            Assert.NotNull(error);
            Assert.Equal(30, Reading(sensor));
        }

        [Fact]
        public void TryRemoveStock_MoreThanAvailable_LeavesTheShelfUntouched()
        {
            using var items = new TempDataFile("MILK-1L|5");
            var sensor = new ShelfStockSensor(items.Path);

            bool removed = sensor.TryRemoveStock("MILK-1L", 6, out string? error);

            Assert.False(removed);
            Assert.NotNull(error);
            Assert.Equal(5, Reading(sensor));
        }

        [Fact]
        public void TryRemoveStock_NonPositiveQuantity_ReturnsFalse()
        {
            using var items = new TempDataFile("MILK-1L|30");
            var sensor = new ShelfStockSensor(items.Path);

            Assert.False(sensor.TryRemoveStock("MILK-1L", 0, out _));
            Assert.False(sensor.TryRemoveStock("MILK-1L", -1, out _));
            Assert.Equal(30, Reading(sensor));
        }

        [Fact]
        public void EmptyShelf_IsCriticalAndStillAvailable()
        {
            using var items = new TempDataFile("MILK-1L|0");
            var sensor = new ShelfStockSensor(items.Path);

            Assert.Equal(0, Reading(sensor));
            Assert.Equal(DeviceStatus.Critical, sensor.Status);
            Assert.True(sensor.IsDataAvailable);
        }

        [Fact]
        public void MissingStartingFile_StaysUnavailableWithoutThrowing()
        {
            var sensor = new ShelfStockSensor(TempDataFile.MissingPath());

            sensor.ReadData();

            Assert.False(sensor.HasItemInventory);
            Assert.False(sensor.IsDataAvailable);
            Assert.Null(sensor.Value);
            Assert.Equal(DeviceStatus.Warning, sensor.Status);
        }

        [Fact]
        public void StartingFileWithNoUsableLines_StaysUnavailable()
        {
            using var items = new TempDataFile("# only a comment", "MILK-1L|not-a-number");
            var sensor = new ShelfStockSensor(items.Path);

            sensor.ReadData();

            Assert.False(sensor.IsDataAvailable);
            Assert.Null(sensor.Value);
        }

        [Fact]
        public void WithoutItemInventory_LoopFilePublishesTheWholeCount()
        {
            using var loop = LoopFile("92");
            var sensor = new ShelfStockSensor(loop.Path);

            sensor.ReadData();

            Assert.False(sensor.HasItemInventory);
            Assert.Equal(92, Reading(sensor));
            Assert.Equal(DeviceStatus.Normal, sensor.Status);
        }

        [Fact]
        public void WithoutItemInventory_LowCount_IsCritical()
        {
            using var loop = LoopFile("9");
            var sensor = new ShelfStockSensor(loop.Path);

            sensor.ReadData();

            Assert.Equal(9, Reading(sensor));
            Assert.Equal(DeviceStatus.Critical, sensor.Status);
        }

        [Fact]
        public void WithoutItemInventory_FractionalCount_IsRejected()
        {
            using var loop = LoopFile("73.5");
            var sensor = new ShelfStockSensor(loop.Path);

            sensor.ReadData();

            Assert.False(sensor.IsDataAvailable);
            Assert.Null(sensor.Value);
        }

        [Fact]
        public void WithoutItemInventory_OverCapacity_IsRejected()
        {
            using var loop = LoopFile("101");
            var sensor = new ShelfStockSensor(loop.Path);

            sensor.ReadData();

            Assert.False(sensor.IsDataAvailable);
            Assert.Null(sensor.Value);
        }

        [Fact]
        public void BrokenItemFile_FallsBackToTheLoopFile()
        {
            using var loop = LoopFile("92");
            var sensor = new ShelfStockSensor(loop.Path, TempDataFile.MissingPath());

            sensor.ReadData();

            Assert.False(sensor.HasItemInventory);
            Assert.Equal(92, Reading(sensor));
            Assert.True(sensor.IsDataAvailable);
        }

        [Fact]
        public void Constructor_NullPath_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new ShelfStockSensor(null!));
        }
    }
}