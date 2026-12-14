using System;
using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;

namespace SmartShop.Services
{
    /// <summary>
    /// Triggers simulated in-store purchases (REQ-KSK-001, REQ-KSK-002): each purchase
    /// removes stock through <see cref="IShelfStock"/> and adds checkout activity to
    /// <see cref="CheckoutSensor"/>. No customer accounts, carts or payments.
    /// SQLite logging is done by whoever subscribes to <see cref="PurchaseCompleted"/>
    /// (e.g. LoggingService), so this class never touches the database directly.
    /// </summary>
    public class KioskPurchaseSimulator
    {
        public const int DefaultStationId = 1;

        private readonly CheckoutSensor _checkoutSensor;
        private readonly ShelfStockSensor _shelfStockSensor;

        public int StationId { get; }

        public KioskPurchaseSimulator(CheckoutSensor checkoutSensor, ShelfStockSensor shelfStockSensor,
                                      int stationId = DefaultStationId)
        {
            _checkoutSensor = checkoutSensor ?? throw new ArgumentNullException(nameof(checkoutSensor));
            _shelfStockSensor = shelfStockSensor ?? throw new ArgumentNullException(nameof(shelfStockSensor));
            StationId = stationId;
        }

        /// <summary>
        /// Buys the given number of units of an item. If the shelf cannot supply them,
        /// nothing changes, nothing is published and the result explains why.
        /// </summary>
        public CommandResult SimulatePurchase(string itemId, int quantity, MessageBus bus)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return new CommandResult(false, "Not purchased", "Choose an item to purchase.");
            }

            if (quantity < 1)
            {
                return new CommandResult(false, "Not purchased", "Quantity must be at least 1.");
            }

            string item = itemId.Trim();
            string? stockError = null;
            bool removed = _shelfStockSensor.TryRemoveStock(item, quantity, out stockError);

            if (removed == false)
            {
                return new CommandResult(false, "Not purchased", stockError);
            }

            TelemetryPayload shelfTelemetry = _shelfStockSensor.GetTelemetry();
            TelemetryPayload checkoutTelemetry = _checkoutSensor.RecordTransaction();

            bus.Publish(shelfTelemetry);
            bus.Publish(checkoutTelemetry);

            return new CommandResult(true, "Purchased " + quantity + " x " + item);
        }
    }
}
