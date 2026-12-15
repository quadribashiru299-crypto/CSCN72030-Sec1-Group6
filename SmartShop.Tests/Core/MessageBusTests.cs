using System;
using SmartShop.Core;
using SmartShop.Models;
using Xunit;

namespace SmartShop.Tests.Core
{
    public class MessageBusTests
    {
        [Fact]
        public void Publish_DeliversPayloadToSubscriber()
        {
            // Arrange
            MessageBus bus = new MessageBus();
            MessageReceiver messageReceiver = new();
            TelemetryPayload? received = null;

            bus.Subscribe(messageReceiver.ReceiveTelemetry, messageReceiver.name);
            bus.Subscribe(payload => received = payload, "TestCapture");

            TelemetryPayload payload = new TelemetryPayload(1, 22.5, "°C", DeviceStatus.Normal);

            // Act
            bus.Publish(payload);

            // Assert
            Assert.NotNull(received);
            Assert.Equal(1, received!.DeviceId);
            Assert.Equal(22.5, received.Value);
        }

        [Fact]
        public void Publish_WhenOneSubscriberThrows_StillDeliversToOtherSubscribers()
        {
            // Arrange
            MessageBus bus = new MessageBus();
            MessageReceiver messageReceiver = new();
            TelemetryPayload? secondReceived = null;

            bus.Subscribe(_ => throw new InvalidOperationException("Boom"), "BrokenReceiver");
            bus.Subscribe(messageReceiver.ReceiveTelemetry, messageReceiver.name);
            bus.Subscribe(payload => secondReceived = payload, "SecondReceiver");

            TelemetryPayload payload = new TelemetryPayload(2, 30.0, "ppm", DeviceStatus.Warning);

            // Act
            bus.Publish(payload);

            // Assert
            Assert.NotNull(secondReceived);
            Assert.Equal(2, secondReceived!.DeviceId);
            Assert.Equal(30.0, secondReceived.Value);
        }
    }
}