using Microsoft.Xrm.Sdk;
using System;

namespace qms_application_arrivaldate_validation
{
    public class ValidateArrivalDateApplication : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity target))
                return;

            var preImage = context.PreEntityImages.Contains("PreImage")
                ? context.PreEntityImages["PreImage"]
                : null;

            DateTime? earliest = GetDate(target, preImage, "qms_earliesteligiblearrivaldate");
            DateTime? latest = GetDate(target, preImage, "qms_latesteligiblearrivaldate");
            DateTime? arrival = GetDate(target, preImage, "qms_arrivaldate");

            if (!earliest.HasValue || !latest.HasValue || !arrival.HasValue)
                return;

            if (arrival.Value < earliest.Value || arrival.Value > latest.Value)
            {
                throw new InvalidPluginExecutionException(
                    $"Arrival Date must be between {earliest.Value:yyyy-MM-dd} and {latest.Value:yyyy-MM-dd}.");
            }
        }

        private DateTime? GetDate(Entity target, Entity preImage, string field)
        {
            if (target.Contains(field))
                return target.GetAttributeValue<DateTime?>(field);

            if (preImage != null && preImage.Contains(field))
                return preImage.GetAttributeValue<DateTime?>(field);

            return null;
        }
    }
}