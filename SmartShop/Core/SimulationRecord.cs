using System.Globalization;

namespace SmartShop.Core
{
    /// <summary>
    /// Parses one record of a looped simulation file. Each record is just the
    /// reading as a number (e.g. <c>22.5</c>, or <c>1</c>/<c>0</c> for on/off
    /// devices); the device and unit come from the class reading the file.
    /// See docs/simulation-file-format.md.
    /// </summary>
    public static class SimulationRecord
    {
        public static bool TryParseValue(string record, out double value)
        {
            value = default;

            if (string.IsNullOrWhiteSpace(record))
            {
                return false;
            }

            return double.TryParse(record.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                   && double.IsFinite(value);
        }
    }
}
