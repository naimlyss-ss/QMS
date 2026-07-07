using Microsoft.Xrm.Sdk;
using System;

namespace qms_actualarrivaldatevalidation
{
    public class ValidateActualArrivalDateApplication : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity target))
                return;

            var preImage = context.PreEntityImages.Contains("PreImage")
                ? context.PreEntityImages["PreImage"]
                : null;

            DateTime? earliest = GetDate(target, preImage, "qms_earliesteligiblearrivaldate");
            DateTime? latest = GetDate(target, preImage, "qms_latesteligiblearrivaldate");
            DateTime? actualArrival = GetDate(target, preImage, "qms_actualarrivaldate");

            if (!earliest.HasValue || !latest.HasValue || !actualArrival.HasValue)
                return;

            if (actualArrival.Value < earliest.Value || actualArrival.Value > latest.Value)
            {
                throw new InvalidPluginExecutionException(
                    $"Arrival Date must be between {earliest.Value:yyyy-MM-dd} and {latest.Value:yyyy-MM-dd}.");
            }

            // If valid → update application status to 5
            if (preImage == null)
                throw new InvalidPluginExecutionException("PreImage is required.");

            var applicationUpdate = new Entity(preImage.LogicalName);
            applicationUpdate.Id = preImage.Id;
            applicationUpdate["qms_applicationstatus"] = new OptionSetValue(5);

            service.Update(applicationUpdate);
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