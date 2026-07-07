using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace qms_update_eligibledates
{
    public class UpdateEligibleDatesApplication : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);

            Guid applicationId;

            if (context.MessageName == "Delete")
            {
                var preImage = context.PreEntityImages["PreImage"];

                applicationId = preImage
                    .GetAttributeValue<EntityReference>("qms_application")
                    .Id;
            }
            else
            {
                var target = (Entity)context.InputParameters["Target"];

                Entity pet = service.Retrieve(
                    target.LogicalName,
                    target.Id,
                    new ColumnSet("qms_application"));

                if (!pet.Contains("qms_application"))
                    return;

                applicationId = pet
                    .GetAttributeValue<EntityReference>("qms_application")
                    .Id;
            }

            var query = new QueryExpression("qms_pets")
            {
                ColumnSet = new ColumnSet(
                    "qms_petearliestimportdate",
                    "qms_petlatestimportdate",
                    "qms_application")
            };

            query.Criteria.AddCondition(
                "qms_application",
                ConditionOperator.Equal,
                applicationId);

            var pets = service.RetrieveMultiple(query);

            if (pets.Entities.Count == 0)
                return;

            DateTime maxEarliest = DateTime.MinValue;
            DateTime minLatest = DateTime.MaxValue;

            foreach (var pet in pets.Entities)
            {
                var earliest = pet.GetAttributeValue<DateTime?>("qms_petearliestimportdate");
                var latest = pet.GetAttributeValue<DateTime?>("qms_petlatestimportdate");

                if (earliest.HasValue && earliest.Value > maxEarliest)
                    maxEarliest = earliest.Value;

                if (latest.HasValue && latest.Value < minLatest)
                    minLatest = latest.Value;
            }

            if (maxEarliest > minLatest)
            {
                throw new InvalidPluginExecutionException(
                    "Invalid application window: no overlapping arrival dates exist across selected pets.");
            }

            Entity application = new Entity("qms_application", applicationId);

            application["qms_earliesteligiblearrivaldate"] = maxEarliest;
            application["qms_latesteligiblearrivaldate"] = minLatest;

            service.Update(application);
        }
    }
}