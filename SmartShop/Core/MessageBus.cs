using SmartShop.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace SmartShop.Core
{
    public class MessageBus
    {
        private readonly List<Action<TelemetryPayload>> Subscribers = new List<Action<TelemetryPayload>>();

        public void Subscribe(Action<TelemetryPayload> getMessageMethod, string subscriberName)
        {
            Subscribers.Add(getMessageMethod);
            Console.WriteLine($"Subscriber {subscriberName} added.");
        }

        public void Publish(TelemetryPayload payload)
        {   
            if(payload == null)
            {
                return;
            }
            foreach (Action<TelemetryPayload> getMessageMethod in Subscribers)
            {
                try
                {
                    getMessageMethod(payload);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error delivering message to subscriber: {ex.Message}");
                }
            }
        }
    }
}
