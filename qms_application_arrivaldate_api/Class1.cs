using Microsoft.Xrm.Sdk;
using System;

namespace qms_application_arrivaldate_api
{
    public class GetArrivalDateWindow : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            var factory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service =
                factory.CreateOrganizationService(context.UserId);

            // Read input
            Guid applicationId =
                (Guid)context.InputParameters["ApplicationId"];

            // Retrieve application
            var application = service.Retrieve(
                "qms_application",
                applicationId,
                new Microsoft.Xrm.Sdk.Query.ColumnSet(
                    "qms_earliesteligiblearrivaldate",
                    "qms_latesteligiblearrivaldate"));

            // Return output
            context.OutputParameters["earliestEligibleArrivalDate"] =
                application.GetAttributeValue<DateTime?>(
                    "qms_earliesteligiblearrivaldate");

            context.OutputParameters["latestEligibleArrivalDate"] =
                application.GetAttributeValue<DateTime?>(
                    "qms_latesteligiblearrivaldate");
        }
    }
}