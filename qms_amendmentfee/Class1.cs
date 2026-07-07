using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace qms_amendmentfee
{
    public class CalculateAmendmentFee : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            var serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service =
                serviceFactory.CreateOrganizationService(context.UserId);

            Guid amendmentRequestId =
                (Guid)context.InputParameters["AmendmentRequestId"];

            decimal totalFee = 0m;

            var amendment = service.Retrieve(
                "qms_amendmentrequest",
                amendmentRequestId,
                new ColumnSet(
                    "qms_isfirstamendment",
                    "qms_application",
                    "qms_feeamount",
                    "qms_surchargeamount"));

            // First amendment is free
            if (amendment.Contains("qms_isfirstamendment"))
            {
                var firstAmendment =
                    amendment.GetAttributeValue<OptionSetValue>("qms_isfirstamendment");

                if (firstAmendment != null && firstAmendment.Value == 1)
                {
                    context.OutputParameters["TotalAmendmentFee"] = 0m;
                    return;
                }
            }

            var applicationRef =
                amendment.GetAttributeValue<EntityReference>("qms_application");

            if (applicationRef == null)
                throw new InvalidPluginExecutionException(
                    "Application is not linked.");

            var application = service.Retrieve(
                "qms_application",
                applicationRef.Id,
                new ColumnSet("qms_arrivaldate"));

            var arrivalDate =
                application.GetAttributeValue<DateTime>("qms_arrivaldate");

            int daysBeforeArrival =
                (arrivalDate.Date - DateTime.UtcNow.Date).Days;

            // More than 30 days before arrival = free
            if (daysBeforeArrival > 30)
            {
                totalFee = 0m;
            }
            else
            {
                decimal fee =
                    amendment.GetAttributeValue<Money>("qms_feeamount")?.Value ?? 0m;

                decimal surcharge =
                    amendment.GetAttributeValue<Money>("qms_surchargeamount")?.Value ?? 0m;

                totalFee = fee + surcharge;
            }

            context.OutputParameters["TotalAmendmentFee"] = totalFee;
        }
    }
}