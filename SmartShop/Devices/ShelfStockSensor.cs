using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SmartShop.Core;
using SmartShop.Models;

namespace SmartShop.Devices
{
    /// <summary>
    /// Reports how many items are on the shelf (REQ-TEL-007) and accepts stock
    /// removals from the kiosk (T24) through <see cref="IShelfStock"/>.
    ///
    /// Two data sources are supported:
    /// <list type="bullet">
    /// <item>an optional per-item file (<c>itemId|quantity</c>) which becomes the
    /// authoritative inventory; the published value is the sum of those counts and
    /// every successful removal updates it;</item>
    /// <item>when no per-item file is configured, the looped simulation file is
    /// used as a read-only total, exactly like the other threshold sensors.</item>
    /// </list>
    /// </summary>
    public sealed class ShelfStockSensor : Sensor, IShelfStock
    {
        public const string SensorKey = "ShelfStockSensor";
        public const int DefaultDeviceId = 4;
        public const string DefaultUnit = "count";

        public const double DefaultLowCritical = 10.0;
        public const double DefaultLowWarning = 20.0;

        /// <summary>One shelf section holds at most this many items.</summary>
        public const double MaxShelfCapacity = 100.0;

        private readonly Dictionary<string, int> _items =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Total units currently on the shelf.</summary>
        public int TotalItems
        {
            get
            {
                int total = 0;

                foreach (int quantity in _items.Values)
                {
                    total += quantity;
                }

                return total;
            }
        }

        /// <summary>Per-item baseline is in use (as opposed to the read-only file).</summary>
        public bool HasItemInventory => _items.Count > 0;

        /// <summary>
        /// Catalog name and per-item warning threshold, mirrored by the kiosk
        /// page (<c>data-warn</c>). Critical means out of stock.
        /// </summary>
        private static readonly Dictionary<string, (string Name, int WarningAt)> Catalog =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["MILK-1L"] = ("Milk 1 L", 10),
                ["BREAD"] = ("Bread", 5),
                ["EGGS-12"] = ("Eggs (12)", 5),
                ["COFFEE-BEAN"] = ("Coffee Beans", 5),
                ["WATER-1L"] = ("Water 1 L", 5),
                ["APPLE"] = ("Apple", 5)
            };

        /// <summary>Current per-item inventory for the kiosk catalog.</summary>
        public IReadOnlyDictionary<string, int> GetInventory() => _items;

        /// <summary>
        /// Builds per-item restock levels for the HMI. Items below their warning
        /// threshold are Warning; a zero count is Critical (out of stock).
        /// </summary>
        public IReadOnlyList<RestockAlert> GetRestockAlerts()
        {
            var alerts = new List<RestockAlert>();

            foreach ((string itemId, (string name, int warningAt)) in Catalog)
            {
                _items.TryGetValue(itemId, out int stock);
                string level = stock <= 0
                    ? RestockAlert.LevelCritical
                    : stock <= warningAt
                        ? RestockAlert.LevelWarning
                        : RestockAlert.LevelNormal;

                alerts.Add(new RestockAlert(itemId, name, stock, warningAt, level));
            }

            return alerts.OrderBy(alert => alert.Level != RestockAlert.LevelCritical)
                .ThenBy(alert => alert.Level != RestockAlert.LevelWarning)
                .ThenBy(alert => alert.ItemId)
                .ToList();
        }

        // Starting inventory, one itemId|quantity per line (Data/shelf_items.txt) - only for the inicial state
        public ShelfStockSensor(
            string dataFilePath,
            string? itemsFilePath = null,
            int deviceId = DefaultDeviceId,
            ThresholdConfig? thresholds = null)
        {
            if (dataFilePath is null)
            {
                throw new ArgumentNullException(nameof(dataFilePath));
            }

            SimulationFilePath = dataFilePath;
            DeviceId = deviceId;
            DeviceName = "Shelf Stock Level";
            Unit = DefaultUnit;
            Thresholds = thresholds ?? new ThresholdConfig
            {
                LowWarning = DefaultLowWarning,
                LowCritical = DefaultLowCritical
            };

            IsDataAvailable = false;
            Status = DeviceStatus.Warning;

            // A single path may be either the per-item starting inventory (T24 kiosk demo)
            // or the looped simulation stream; the per-item format is detected by parsing it.
            string? inventoryPath = itemsFilePath ?? dataFilePath;

            if (inventoryPath is not null)
            {
                LoadItems(inventoryPath);

                if (_items.Count > 0)
                {
                    RefreshFromItems();
                }
            }
        }

        /// <summary>
        /// Refreshes from the per-item inventory when one is loaded; otherwise the
        /// base class reads the next looped record.
        /// </summary>
        public override void ReadData()
        {
            if (_items.Count > 0)
            {
                RefreshFromItems();
                return;
            }

            base.ReadData();
        }

        public bool TryRestock(string? itemId, int quantity, out string? error)
        {
            if (string.IsNullOrWhiteSpace(itemId) || !_items.ContainsKey(itemId))
                error = "Choose an existing product.";
            else if (quantity <= 0)
                error = "Enter a positive quantity.";
            else if (quantity > MaxShelfCapacity - TotalItems)
                error = $"Only {MaxShelfCapacity - TotalItems} spaces left on the shelf.";
            else
            {
                _items[itemId] += quantity;
                RefreshFromItems();
                error = null;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Takes stock away for a completed sale. The change is applied only when
        /// the whole request can be satisfied, so a refused sale leaves the shelf
        /// untouched.
        /// </summary>
        public bool TryRemoveStock(string itemId, int quantity, out string? errorMessage)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                errorMessage = "Item id is required.";
                return false;
            }

            if (quantity <= 0)
            {
                errorMessage = "Quantity must be a positive number.";
                return false;
            }

            if (!_items.TryGetValue(itemId, out int available))
            {
                errorMessage = $"Unknown item '{itemId}'.";
                return false;
            }

            if (available < quantity)
            {
                errorMessage = $"Only {available} unit(s) of '{itemId}' left.";
                return false;
            }

            _items[itemId] = available - quantity;
            errorMessage = null;
            RefreshFromItems();
            return true;
        }

        /// <summary>
        /// Range check for the looped-file mode: a shelf count is a whole number
        /// between zero and the section capacity.
        /// </summary>
        public override bool Validate()
        {
            bool isValid = CandidateValue is double items
                && double.IsFinite(items)
                && items >= 0.0
                && items <= MaxShelfCapacity
                && items == Math.Floor(items);

            IsDataAvailable = isValid;
            return isValid;
        }

        private void RefreshFromItems()
        {
            Value = TotalItems;
            IsDataAvailable = true;
            LastUpdated = DateTime.UtcNow;
            ClassifyStatus();
        }

        private void LoadItems(string itemsFilePath)
        {
            _items.Clear();

            try
            {
                foreach (string rawLine in File.ReadAllLines(itemsFilePath))
                {
                    string line = rawLine.Trim();

                    if (line.Length == 0 || line.StartsWith('#'))
                    {
                        continue;
                    }

                    string[] fields = line.Split('|');

                    if (fields.Length != 2)
                    {
                        continue;
                    }

                    string itemId = fields[0].Trim();

                    if (itemId.Length == 0)
                    {
                        continue;
                    }

                    if (int.TryParse(
                        fields[1].Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int quantity) && quantity >= 0)
                    {
                        _items[itemId] = quantity;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException
                                       || ex is UnauthorizedAccessException
                                       || ex is ArgumentException
                                       || ex is NotSupportedException)
            {
                // A broken inventory file must not crash the HMI (REQ-NFR-REL-001).
                _items.Clear();
            }
        }
    }
}

