using SmartShop.Devices;
using SmartShop.Models;

namespace SmartShop.Tests.Devices;

public class SensorAutomationTests
{
    [Fact]
    public void EntranceLock_FollowsOccupancyUntilManualOverride()
    {
        using var data = new TempDataFile("20", "invalid", "8");
        var sensor = new OccupancySensor(data.Path);
        var entranceLock = new EntranceLockController();

        sensor.ReadData();
        entranceLock.ApplyOccupancy(sensor.GetTelemetry());
        Assert.True(entranceLock.IsLocked);

        sensor.ReadData();
        entranceLock.ApplyOccupancy(sensor.GetTelemetry());
        Assert.True(entranceLock.IsLocked);

        entranceLock.SetAutomaticMode(false);
        sensor.ReadData();
        entranceLock.ApplyOccupancy(sensor.GetTelemetry());
        entranceLock.ReadData();
        Assert.True(entranceLock.IsLocked);

        entranceLock.SetAutomaticMode(true);
        entranceLock.ApplyOccupancy(sensor.GetTelemetry());
        Assert.False(entranceLock.IsLocked);
    }

    [Fact]
    public void Alarm_FollowsSmokeUntilManualCommand()
    {
        using var data = new TempDataFile("50", "invalid", "0", "50");
        var sensor = new SmokeDetector(data.Path);
        var alarm = new AlarmController();

        sensor.ReadData();
        alarm.ApplySmoke(sensor.GetTelemetry());
        Assert.Equal(AlarmController.StateActive, alarm.GetConfig().State);

        sensor.ReadData();
        alarm.ApplySmoke(sensor.GetTelemetry());
        Assert.Equal(AlarmController.StateActive, alarm.GetConfig().State);

        sensor.ReadData();
        alarm.ApplySmoke(sensor.GetTelemetry());
        Assert.Equal(AlarmController.StateInactive, alarm.GetConfig().State);

        Assert.True(alarm.SetConfig(new CommandRequest(alarm.DeviceId, "Inactive", "admin")).IsSuccess);
        sensor.ReadData();
        var criticalReading = sensor.GetTelemetry();
        alarm.ApplySmoke(criticalReading);
        alarm.ReadData();
        Assert.Equal(AlarmController.StateInactive, alarm.GetConfig().State);

        alarm.SetAutomaticMode(true);
        alarm.ApplySmoke(criticalReading);
        Assert.Equal(AlarmController.StateActive, alarm.GetConfig().State);
    }

    [Fact]
    public void Ventilation_FollowsTemperatureAndKeepsManualFanSpeed()
    {
        using var data = new TempDataFile("24", "19", "22", "24");
        var sensor = new StoreTemperatureSensor(data.Path);
        var ventilation = new VentilationController(9, "Ventilation", "Auto", 0);

        ventilation.ApplyTemperature(sensor.GetTelemetry(), sensor.Thresholds);
        Assert.Equal("Cool", ventilation.HvacMode);

        ventilation.ApplyTemperature(sensor.GetTelemetry(), sensor.Thresholds);
        Assert.Equal("Heat", ventilation.HvacMode);

        ventilation.ApplyTemperature(sensor.GetTelemetry(), sensor.Thresholds);
        Assert.Equal(0, ventilation.FanSpeedPercent);

        Assert.True(ventilation.SetConfig(new CommandRequest(ventilation.DeviceId, "40", "admin")).IsSuccess);
        ventilation.ApplyTemperature(sensor.GetTelemetry(), sensor.Thresholds);
        Assert.Equal(40, ventilation.FanSpeedPercent);
    }
}
