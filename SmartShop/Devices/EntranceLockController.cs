using System;
using System.Collections.Generic;
using System.IO;
using SmartShop.Core;
using SmartShop.Models;

namespace SmartShop.Devices
{
    /// <summary>
    /// Simulated entrance-lock actuator.
    /// Can follow occupancy readings or replay a file for standalone simulations.
    /// </summary>
    public sealed class EntranceLockController : Controller
    {
        public const string DeviceKey = "EntranceLockController";
        public const int DefaultDeviceId = 11;
        public const string StateLocked = "Locked";
        public const string StateUnlocked = "Unlocked";
        public const string TelemetryUnit = "bool";

        private readonly string? _dataFilePath;
        private int _nextRecordIndex;

        public bool IsLocked => CurrentConfig.State == StateLocked;
        public bool IsManualOverride { get; private set; }
        public string? LastPreviousState { get; private set; }
        public string? LastReadError { get; private set; }

        public EntranceLockController(string? dataFilePath = null, int deviceId = DefaultDeviceId)
        {
            _dataFilePath = dataFilePath;

            DeviceId = deviceId;
            DeviceName = "Entrance Lock";
            CurrentConfig = new DeviceConfig
            {
                State = StateUnlocked,
                Value = null
            };

            if (dataFilePath is null)
            {
                ConfirmState(StateUnlocked);
            }
            else
            {
                Status = DeviceStatus.Warning;
            }
        }

        public override void ReadData()
        {
            if (IsManualOverride || _dataFilePath is null)
            {
                return;
            }

            List<string> records;

            try
            {
                records = LoadRecords(_dataFilePath);
            }
            catch (Exception ex) when (ex is IOException
                                       || ex is UnauthorizedAccessException
                                       || ex is ArgumentException
                                       || ex is NotSupportedException)
            {
                MarkUnavailable($"Cannot read simulation file '{_dataFilePath}': {ex.Message}");
                return;
            }

            if (records.Count == 0)
            {
                MarkUnavailable($"Simulation file '{_dataFilePath}' has no records.");
                return;
            }

            int index = _nextRecordIndex % records.Count;
            _nextRecordIndex = index + 1;
            string record = records[index];

            string? state = TryParseRecord(record);

            if (state is null)
            {
                MarkUnavailable($"Invalid entrance lock record: '{record}'");
                return;
            }

            ConfirmState(state);
        }

        public void ApplyOccupancy(TelemetryPayload reading)
        {
            if (IsManualOverride || !reading.IsDataAvailable)
            {
                return;
            }

            ConfirmState(reading.Status == DeviceStatus.Critical ? StateLocked : StateUnlocked);
        }

        public override CommandResult SetConfig(CommandRequest cmd)
        {
            string currentState = CurrentConfig.State;

            if (cmd is null)
            {
                return new CommandResult(false, currentState, "No command was received.");
            }

            LastPreviousState = currentState;

            if (cmd.DeviceId != DeviceId)
            {
                return new CommandResult(
                    false,
                    currentState,
                    $"Command was addressed to device {cmd.DeviceId}, not the entrance lock ({DeviceId}).");
            }

            if (string.IsNullOrWhiteSpace(cmd.AdminUserId))
            {
                return new CommandResult(
                    false,
                    currentState,
                    "Command rejected: an authenticated administrator is required.");
            }

            string? requestedState = NormalizeState(cmd.RequestedState);

            if (requestedState is null)
            {
                return new CommandResult(
                    false,
                    currentState,
                    $"Unsupported state '{cmd.RequestedState}'. Use '{StateLocked}' or '{StateUnlocked}'.");
            }

            ConfirmState(requestedState);
            IsManualOverride = true;
            return new CommandResult(true, requestedState);
        }

        private void ConfirmState(string state)
        {
            CurrentConfig = new DeviceConfig { State = state };
            IsDataAvailable = true;
            Status = DeviceStatus.Normal;
            LastReadError = null;
            LastUpdated = DateTime.UtcNow;
        }

        public void SetAutomaticMode(bool enabled) => IsManualOverride = !enabled;

        public void ResumeSimulation() => SetAutomaticMode(true);

        public override TelemetryPayload GetTelemetry()
        {
            double value = IsLocked ? 1 : 0;

            return new TelemetryPayload(DeviceId, value, TelemetryUnit, Status, IsDataAvailable)
            {
                Timestamp = LastUpdated == default ? DateTime.UtcNow : LastUpdated
            };
        }

        public static string? NormalizeState(string? requestedState)
        {
            string trimmed = requestedState?.Trim() ?? string.Empty;

            if (string.Equals(trimmed, StateLocked, StringComparison.OrdinalIgnoreCase))
            {
                return StateLocked;
            }

            if (string.Equals(trimmed, StateUnlocked, StringComparison.OrdinalIgnoreCase))
            {
                return StateUnlocked;
            }

            return null;
        }

        private static List<string> LoadRecords(string dataFilePath)
        {
            var records = new List<string>();

            foreach (string rawLine in File.ReadAllLines(dataFilePath))
            {
                string line = rawLine.Trim();

                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }

                records.Add(line);
            }

            return records;
        }

        private static string? TryParseRecord(string record)
        {
            if (!SimulationRecord.TryParseValue(record, out double value))
            {
                return null;
            }

            if (value == 1)
            {
                return StateLocked;
            }

            if (value == 0)
            {
                return StateUnlocked;
            }

            return null;
        }

        private void MarkUnavailable(string reason)
        {
            // Keep the previous confirmed state as the last known state.
            IsDataAvailable = false;
            Status = DeviceStatus.Warning;
            LastReadError = reason;
            LastUpdated = DateTime.UtcNow;
        }
    }
}
