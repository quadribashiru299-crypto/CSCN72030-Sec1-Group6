using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using SmartShop.Services;

namespace SmartShop.Tests.Integration
{
    /// <summary>
    /// M2 integration tests for the checkout area (Bashiru): KioskPurchaseSimulator,
    /// CheckoutSensor and CheckoutStationController working together, driven by the
    /// real looped simulation files shipped in SmartShop/Data.
    /// Test IDs match docs/test-plan-checkout-kiosk.md.
    /// </summary>
    public class CheckoutKioskIntegrationTests
    {
        private const string Admin = "admin-01";

        /// <summary>
        /// Real ShelfStockSensor built from a starting inventory. The sensor reads the
        /// file once, so the temporary file can be removed right away.
        /// </summary>
        
        private static ShelfStockSensor CreateShelf(params string[] lines)
        {
            TempDataFile file = new TempDataFile(lines);
            ShelfStockSensor shelf = new ShelfStockSensor(file.Path);
            file.Dispose();
            return shelf;
        }


        /// <summary>Path of a simulation file copied to the test output from SmartShop/Data.</summary>
        private static string ShippedDataFile(string fileName)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", fileName);
            Assert.True(File.Exists(path), $"Shipped simulation file not found at '{path}'.");
            return path;
        }

        private static int RecordCount(string path) =>
            File.ReadAllLines(path)
                .Select(line => line.Trim())
                .Count(line => line.Length > 0 && !line.StartsWith('#'));

        // IT-CHK-01
        [Fact]
        public void ShippedCheckoutSensorFile_EveryRecordIsValid_AndCoversAllStatusBands()
        {
            string path = ShippedDataFile("checkout_sensor.txt");
            var sensor = new CheckoutSensor(path);
            var statuses = new HashSet<DeviceStatus>();

            int records = RecordCount(path);
            Assert.True(records > 0);

            for (int i = 0; i < records; i++)
            {
                sensor.GetTelemetry();
                Assert.True(sensor.IsDataAvailable, $"Record {i + 1}: {sensor.LastReadError}");
                statuses.Add(sensor.Status);
            }

            Assert.Contains(DeviceStatus.Normal, statuses);
            Assert.Contains(DeviceStatus.Warning, statuses);
            Assert.Contains(DeviceStatus.Critical, statuses);
        }

        // IT-CHK-02
        [Fact]
        public void ShippedCheckoutSensorFile_LoopsBackToFirstRecord()
        {
            string path = ShippedDataFile("checkout_sensor.txt");
            var sensor = new CheckoutSensor(path);

            sensor.GetTelemetry();
            double? first = sensor.Value;
            for (int i = 1; i < RecordCount(path); i++)
            {
                sensor.GetTelemetry();
            }
            sensor.GetTelemetry(); // wraps

            Assert.Equal(first, sensor.Value);
            Assert.True(sensor.IsDataAvailable);
        }

        // IT-CSC-01
        [Fact]
        public void ShippedCheckoutStationFile_EveryRecordIsValid_AndHasBothLaneStates()
        {
            string path = ShippedDataFile("checkout_station.txt");
            var controller = new CheckoutStationController(path);
            var states = new HashSet<string>();

            int records = RecordCount(path);
            Assert.True(records > 0);

            for (int i = 0; i < records; i++)
            {
                controller.ReadData();
                Assert.True(controller.IsDataAvailable, $"Record {i + 1}: {controller.LastReadError}");
                states.Add(controller.GetConfig().State);
            }

            Assert.Contains(CheckoutStationController.StateOpen, states);
            Assert.Contains(CheckoutStationController.StateClosed, states);
        }

        // IT-KSK-01
        [Fact]
        public void KioskPurchase_ReducesShelfStock_AndRaisesCheckoutActivity()
        {
            using var file = new TempDataFile("5");
            var sensor = new CheckoutSensor(file.Path);
            var shelf = CreateShelf("MILK-1L|3");
            var kiosk = new KioskPurchaseSimulator(sensor, shelf);
            MessageBus bus = new();


            sensor.GetTelemetry(); // 5 customers: Normal

            CommandResult result = kiosk.SimulatePurchase("MILK-1L", 1, bus);

            Assert.True(result.IsSuccess, result.ErrorMessage);
            Assert.Equal(2, shelf.TotalItems);
            Assert.Equal(6, sensor.Value);
            Assert.Equal(1, sensor.TotalTransactions);
            Assert.Equal(DeviceStatus.Warning, sensor.Status); // crossed HighWarning (6)
        }

        // IT-KSK-02
        [Fact]
        public void KioskPurchase_OutOfStock_ChangesNeitherShelfNorCheckout()
        {
            using var file = new TempDataFile("2");
            var sensor = new CheckoutSensor(file.Path);
            ShelfStockSensor shelf = CreateShelf("MILK-1L|1");
            var bus = new MessageBus();
            var published = new List<TelemetryPayload>();
            bus.Subscribe(payload => published.Add(payload), "test listener");
            var kiosk = new KioskPurchaseSimulator(sensor, shelf);
            sensor.GetTelemetry();

            CommandResult result = kiosk.SimulatePurchase("MILK-1L", 2, bus);

            Assert.False(result.IsSuccess);
            Assert.NotNull(result.ErrorMessage);
            Assert.Equal(1, shelf.TotalItems);
            Assert.Equal(2, sensor.Value);
            Assert.Equal(0, sensor.TotalTransactions);
            Assert.Equal(0, published.Count);
        }

        // IT-KSK-03
        [Fact]
        public void KioskPurchase_RaisesPurchaseCompleted_ForLogging()
        {
            var sensor = new CheckoutSensor(TempDataFile.MissingPath());
            ShelfStockSensor shelf = CreateShelf("BREAD|10");
            var bus = new MessageBus();
            var published = new List<TelemetryPayload>();
            bus.Subscribe(payload => published.Add(payload), "test listener");
            var kiosk = new KioskPurchaseSimulator(sensor, shelf);

            kiosk.SimulatePurchase("BREAD", 3, bus);

            Assert.Equal(2, published.Count);
            Assert.Equal(ShelfStockSensor.DefaultDeviceId, published[0].DeviceId);
            Assert.Equal(7, published[0].Value);
            Assert.Equal(CheckoutSensor.DefaultDeviceId, published[1].DeviceId);
            Assert.Equal(1, published[1].Value);
        }

        // IT-KSK-04
        [Fact]
        public void KioskPurchase_ThenNextSimulationReading_ResumesLoopedValue()
        {
            using var file = new TempDataFile("3", "1");
            var sensor = new CheckoutSensor(file.Path);
            ShelfStockSensor shelf = CreateShelf("EGGS|5");
            var kiosk = new KioskPurchaseSimulator(sensor, shelf);
            MessageBus bus = new MessageBus();

            sensor.GetTelemetry();                 // 3
            kiosk.SimulatePurchase("EGGS", 1, bus); // 4
            Assert.Equal(4, sensor.Value);

            sensor.GetTelemetry();                 // next looped record replaces it
            Assert.Equal(1, sensor.Value);
            Assert.Equal(1, sensor.TotalTransactions); // purchase count is kept
        }

        // IT-KSK-05
        [Fact]
        public void KioskPurchase_WhileSensorFileMissing_StillRecordsActivity()
        {
            var sensor = new CheckoutSensor(TempDataFile.MissingPath());
            var shelf = CreateShelf("MILK-1L|1");
            var kiosk = new KioskPurchaseSimulator(sensor, shelf);
            MessageBus bus = new();
            sensor.GetTelemetry(); // unavailable, no crash

            CommandResult result = kiosk.SimulatePurchase("MILK-1L", 1, bus);

            Assert.True(result.IsSuccess);
            Assert.True(sensor.IsDataAvailable);
            Assert.Equal(1, sensor.Value);
        }

        [Fact]
        public void ShippedShelfStartingFile_LoadsAndIsNormal_AndOnlyChangesThroughPurchases()
        {
            var shelf = new ShelfStockSensor(ShippedDataFile("shelf_items.txt"));
            var sensor = new CheckoutSensor(TempDataFile.MissingPath());
            var kiosk = new KioskPurchaseSimulator(sensor, shelf);
            MessageBus bus = new();

            Assert.True(shelf.IsDataAvailable);
            Assert.Equal(DeviceStatus.Normal, shelf.Status);
            int startingTotal = shelf.TotalItems;

            for (int i = 0; i < 20; i++)
            {
                shelf.GetTelemetry();
            }
            Assert.Equal(startingTotal, shelf.TotalItems);

            kiosk.SimulatePurchase("MILK-1L", 2, bus);
            Assert.Equal(startingTotal - 2, shelf.TotalItems);
        }

        // IT-CSC-02
        [Fact]
        public void LaneCommand_WithoutAdmin_IsRejected_AndTelemetryStillShowsOpen()
        {
            using var file = new TempDataFile("1");
            var controller = new CheckoutStationController(file.Path);
            controller.ReadData();

            CommandResult result = controller.SetConfig(
                new CommandRequest(controller.DeviceId, "Closed", adminUserId: ""));

            Assert.False(result.IsSuccess);
            Assert.Equal(1, controller.GetTelemetry().Value);
            Assert.False(controller.IsManualOverride);
        }

        // IT-CSC-03
        [Fact]
        public void LaneCommand_ByAdmin_OverridesSimulation_UntilResumed()
        {
            using var file = new TempDataFile("1");
            var controller = new CheckoutStationController(file.Path);
            controller.ReadData(); // Open from file

            CommandResult result = controller.SetConfig(
                new CommandRequest(controller.DeviceId, "Closed", Admin));
            controller.ReadData(); // file says Open, override wins

            Assert.True(result.IsSuccess);
            Assert.Equal(CheckoutStationController.StateOpen, controller.LastPreviousState);
            Assert.Equal(0, controller.GetTelemetry().Value);

            controller.ResumeSimulation();
            controller.ReadData();

            Assert.Equal(1, controller.GetTelemetry().Value);
        }

        // IT-CSC-04
        [Fact]
        public void LaneCommand_DeviceFails_StateUnchanged_AndNoOverride()
        {
            var controller = new CheckoutStationController { SimulateCommandFailure = true };

            CommandResult result = controller.SetConfig(
                new CommandRequest(controller.DeviceId, "Closed", Admin));

            Assert.False(result.IsSuccess);
            Assert.Equal(CheckoutStationController.StateOpen, result.ConfirmedState);
            Assert.True(controller.IsLaneOpen);
            Assert.False(controller.IsManualOverride);
        }
    }
}
