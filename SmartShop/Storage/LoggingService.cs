using SmartShop.Core;
using SmartShop.Models;

namespace SmartShop.Storage
{
    // connects the Logger to the MessageBus and to admin commands
    public sealed class LoggingService
    {
        private Logger logger;
        private MessageBus bus;

        public LoggingService(Logger logger, MessageBus bus)
        {
            this.logger = logger;
            this.bus = bus;
        }

        // this method is for the message bus subscribers list
        public void LogTelemetry(TelemetryPayload payload)
        {
            logger.SaveEvent(payload);
        }

        // this now replaces calling controller.SetConfig(cmd) directly and audits the admin action
        public CommandResult Execute(Controller controller, CommandRequest cmd)
        {
            long auditId = logger.StartAudit(cmd, controller.CurrentConfig.State);
            CommandResult result = controller.SetConfig(cmd);
            logger.FinishAudit(auditId, result);
            bus.Publish(controller.GetTelemetry());
            return result;
        }
    }
}