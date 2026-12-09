using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using SmartShop.Services;

namespace SmartShop.Tests.Services
{
    public class KioskPurchaseSimulatorTests
    {
        private const int ShelfDeviceId = ShelfStockSensor.DefaultDeviceId;
        private const int CheckoutDeviceId = CheckoutSensor.DefaultDeviceId;

        private static ShelfStockSensor CreateShelf(params string[] lines)
        {
            TempDataFile file = new TempDataFile(lines);
            ShelfStockSensor shelf = new ShelfStockSensor(file.Path);
            file.Dispose();
            return shelf;
        }

        private static List<TelemetryPayload> ListenOn(MessageBus bus)
        {
            List<TelemetryPayload> received = new List<TelemetryPayload>();
            bus.Subscribe(payload => received.Add(payload), "test listener");
            return received;
        }

        [Fact]
        public void SimulatePurchase_RemovesStockAndAddsCheckoutActivity()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|5", "BREAD|3");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);
            MessageBus bus = new();


            CommandResult result = kiosk.SimulatePurchase("MILK-1L", 2, bus);

            Assert.True(result.IsSuccess);
            Assert.Null(result.ErrorMessage);
            Assert.Contains("MILK-1L", result.ConfirmedState);
            Assert.Equal(6, shelf.TotalItems);
            Assert.Equal(6.0, shelf.Value);
            Assert.Equal(1, checkout.TotalTransactions);
        }

        [Fact]
        public void SimulatePurchase_PublishesShelfAndCheckoutTelemetryToTheMessageBus()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|30");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            MessageBus bus = new MessageBus();
            List<TelemetryPayload> received = ListenOn(bus);
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);

            kiosk.SimulatePurchase("MILK-1L", 4, bus);

            Assert.Equal(2, received.Count);
            Assert.Equal(ShelfDeviceId, received[0].DeviceId);
            Assert.Equal(26.0, received[0].Value);
            Assert.Equal(CheckoutDeviceId, received[1].DeviceId);
            Assert.Equal(1.0, received[1].Value);
        }

        [Fact]
        public void SimulatePurchase_LowStock_PublishesCriticalShelfStatus()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|12");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            MessageBus bus = new MessageBus();
            List<TelemetryPayload> received = ListenOn(bus);
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);

            kiosk.SimulatePurchase("MILK-1L", 5, bus);

            Assert.Equal(7.0, received[0].Value);
            Assert.Equal(DeviceStatus.Critical, received[0].Status);
        }

        [Fact]
        public void SimulatePurchase_NotEnoughStock_ChangesAndPublishesNothing()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|1");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            MessageBus bus = new MessageBus();
            List<TelemetryPayload> received = ListenOn(bus);
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);

            CommandResult result = kiosk.SimulatePurchase("MILK-1L", 2, bus);

            Assert.False(result.IsSuccess);
            Assert.NotNull(result.ErrorMessage);
            Assert.Equal(1, shelf.TotalItems);
            Assert.Equal(0, checkout.TotalTransactions);
            Assert.Equal(0, received.Count);
        }

        [Fact]
        public void SimulatePurchase_UnknownItem_IsRejected()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|5");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            MessageBus bus = new MessageBus();
            List<TelemetryPayload> received = ListenOn(bus);
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);

            CommandResult result = kiosk.SimulatePurchase("BREAD", 1, bus);

            Assert.False(result.IsSuccess);
            Assert.Contains("Unknown item", result.ErrorMessage);
            Assert.Equal(5, shelf.TotalItems);
            Assert.Equal(0, received.Count);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void SimulatePurchase_NoItem_IsRejected(string itemId)
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|5");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);
            MessageBus bus = new();

            CommandResult result = kiosk.SimulatePurchase(itemId, 1, bus);

            Assert.False(result.IsSuccess);
            Assert.Equal(5, shelf.TotalItems);
            Assert.Equal(0, checkout.TotalTransactions);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-3)]
        public void SimulatePurchase_NonPositiveQuantity_IsRejected(int quantity)
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|5");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);
            MessageBus bus = new();

            CommandResult result = kiosk.SimulatePurchase("MILK-1L", quantity, bus);

            Assert.False(result.IsSuccess);
            Assert.Equal(5, shelf.TotalItems);
            Assert.Equal(0, checkout.TotalTransactions);
        }

        [Fact]
        public void KioskDoesNothingUntilSimulatePurchaseIsCalled()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|5");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            MessageBus bus = new MessageBus();
            List<TelemetryPayload> received = ListenOn(bus);
            KioskPurchaseSimulator kiosk = new KioskPurchaseSimulator(checkout, shelf);

            Thread.Sleep(50);
            shelf.ReadData();

            Assert.Equal(5, shelf.TotalItems);
            Assert.Equal(0, checkout.TotalTransactions);
            Assert.Equal(0, received.Count);
        }

        [Fact]
        public void Constructor_NullDependencies_Throw()
        {
            ShelfStockSensor shelf = CreateShelf("MILK-1L|5");
            CheckoutSensor checkout = new CheckoutSensor(TempDataFile.MissingPath());
            MessageBus bus = new MessageBus();

            Assert.Throws<ArgumentNullException>(() => new KioskPurchaseSimulator(checkout, null!));
            Assert.Throws<ArgumentNullException>(() => new KioskPurchaseSimulator(null!, shelf));
        }
    }
}