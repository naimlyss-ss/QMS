using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace qms_petbreedcode
{
    public class breedCode : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            // Get services
            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider
                .GetService(typeof(IPluginExecutionContext));

            ITracingService tracing =
                (ITracingService)serviceProvider
                .GetService(typeof(ITracingService));

            IOrganizationServiceFactory factory =
                (IOrganizationServiceFactory)serviceProvider
                .GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service =
                factory.CreateOrganizationService(context.UserId);


            try
            {
                // Only Create message
                if (context.MessageName != "Create")
                    return;


                // Get Target
                if (!context.InputParameters.Contains("Target"))
                    return;


                Entity entity =
                    (Entity)context.InputParameters["Target"];


                if (entity.LogicalName != "qms_breed")
                    return;



                // Check Species
                if (!entity.Contains("qms_species"))
                {
                    throw new InvalidPluginExecutionException(
                        "Species is required.");
                }


                OptionSetValue species =
                    entity.GetAttributeValue<OptionSetValue>(
                        "qms_species");


                string prefix = "";

                switch (species.Value)
                {
                    case 1:
                        // Dog choice value
                        prefix = "DOG";
                        break;


                    case 2:
                        // Cat choice value
                        prefix = "CAT";
                        break;


                    default:
                        throw new InvalidPluginExecutionException(
                            "Unsupported species.");
                }



                // Find latest number
                QueryExpression query =
                    new QueryExpression("qms_breed");

                query.ColumnSet =
                    new ColumnSet("qms_breedcode");


                query.Criteria.AddCondition(
                    "qms_breedcode",
                    ConditionOperator.BeginsWith,
                    prefix);


                query.AddOrder(
                    "qms_breedcode",
                    OrderType.Descending);


                query.TopCount = 1;


                EntityCollection records =
                    service.RetrieveMultiple(query);



                int nextNumber = 1;


                if (records.Entities.Count > 0)
                {
                    string lastNumber =
                        records.Entities[0]
                        .GetAttributeValue<string>(
                            "qms_breedcode");


                    // Remove DOG/CAT prefix
                    string numberPart =
                        lastNumber.Substring(3);


                    nextNumber =
                        int.Parse(numberPart) + 1;
                }



                // Generate ID
                string petNumber =
                    prefix + nextNumber.ToString("D6");



                // Set value
                entity["qms_breedcode"] = petNumber;


                tracing.Trace(
                    "Generated Pet Number: " + petNumber);
            }
            catch (Exception ex)
            {
                tracing.Trace(
                    "GeneratePetNumber Error: " + ex.Message);

                throw new InvalidPluginExecutionException(
                    ex.Message);
            }
        }
    }
}