using Microsoft.Xrm.Sdk;
using System;

namespace qms_rabiessampling_datevalidation
{
    public class ValidateSerologyDate : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = serviceFactory.CreateOrganizationService(context.UserId);

            if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity))
                return;

            Entity target = (Entity)context.InputParameters["Target"];

            // Use PreImage for updates
            Entity preImage = null;
            if (context.PreEntityImages.Contains("PreImage"))
            {
                preImage = context.PreEntityImages["PreImage"];
            }

            DateTime? vaccinationDate = GetDate(target, preImage, "qms_lastrabiesvaccinationdate");
            DateTime? samplingDate = GetDate(target, preImage, "qms_rabiesserologysamplingdate");

            if (!vaccinationDate.HasValue || !samplingDate.HasValue)
                return; // or throw exception if mandatory

            DateTime minAllowedDate = vaccinationDate.Value.AddDays(28);

            if (samplingDate.Value < minAllowedDate)
            {
                throw new InvalidPluginExecutionException(
                    "Serology Sampling Date must be at least 28 days after Last Rabies Vaccination Date.");
            }
            ITracingService tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            tracing.Trace("Plugin started");
        }

        private DateTime? GetDate(Entity target, Entity preImage, string fieldName)
        {
            if (target.Contains(fieldName))
                return target.GetAttributeValue<DateTime?>(fieldName);

            if (preImage != null && preImage.Contains(fieldName))
                return preImage.GetAttributeValue<DateTime?>(fieldName);

            return null;
        }
    }

}
