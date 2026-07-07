using Microsoft.Xrm.Sdk;
using System;

namespace qms_paymentsuccessed
{
    public class UpdateApplicationStatusOnPayment : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity))
                return;

            Entity target = (Entity)context.InputParameters["Target"];

            if (target.LogicalName != "qms_transaction")
                return;

            if (!target.Contains("qms_paymentstatus"))
                return;

            var paymentStatus = target.GetAttributeValue<OptionSetValue>("qms_paymentstatus");

            if (paymentStatus == null || paymentStatus.Value != 2)
                return;

            if (!context.PreEntityImages.Contains("PreImage"))
                throw new InvalidPluginExecutionException("PreImage is required.");

            Entity preImage = context.PreEntityImages["PreImage"];

            var applicationRef =
                preImage.GetAttributeValue<EntityReference>("qms_application");

            if (applicationRef == null)
                return;

            // Retrieve Application to get current owner
            Entity application = service.Retrieve(
                "qms_application",
                applicationRef.Id,
                new Microsoft.Xrm.Sdk.Query.ColumnSet("ownerid"));

            EntityReference currentOwner =
                application.GetAttributeValue<EntityReference>("ownerid");

            Entity applicationUpdate = new Entity("qms_application");
            applicationUpdate.Id = applicationRef.Id;

            if (currentOwner != null)
            {
                applicationUpdate["qms_originalowner"] = currentOwner;
            }

            // Update status
            applicationUpdate["qms_applicationstatus"] = new OptionSetValue(6);

            // Assign to Team
            applicationUpdate["ownerid"] = new EntityReference(
                "team",
                new Guid("2ce3ad88-9170-f111-ab0f-70a8a501d137")
            );

            service.Update(applicationUpdate);
        }
    }
}