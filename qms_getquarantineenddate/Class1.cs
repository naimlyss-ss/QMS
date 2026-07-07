using Microsoft.Xrm.Sdk;
using System;

namespace qms_getquarantineenddate
{
    public class CalculateQuarantineEndDate : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            var factory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service = factory.CreateOrganizationService(context.UserId);

            try
            {
                string applicationId =
                    context.InputParameters["ApplicationId"]?.ToString();

                int quarantineDuration =
                    Convert.ToInt32(context.InputParameters["QuarantineDuration"]);

                if (string.IsNullOrWhiteSpace(applicationId))
                    throw new InvalidPluginExecutionException(
                        "ApplicationId is required.");

                Guid applicationGuid = Guid.Parse(applicationId);

                Entity application =
                    service.Retrieve(
                        "qms_application",
                        applicationGuid,
                        new Microsoft.Xrm.Sdk.Query.ColumnSet(
                            "qms_arrivaldate"));

                if (!application.Contains("qms_arrivaldate"))
                    throw new InvalidPluginExecutionException(
                        "Arrival Date is missing.");

                DateTime arrivalDate =
                    application.GetAttributeValue<DateTime>("qms_arrivaldate");

                DateTime quarantineEndDate =
                    arrivalDate.AddDays(quarantineDuration);

                Entity updateApplication =
                    new Entity("qms_application", applicationGuid);

                updateApplication["qms_quarantineduration"] =
                    quarantineDuration;

                updateApplication["qms_quarantineenddate"] =
                    quarantineEndDate;

                service.Update(updateApplication);

                context.OutputParameters["QuarantineEndDate"] =
                    quarantineEndDate;
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException(
                    $"Error calculating quarantine end date: {ex.Message}");
            }
        }
    }
}