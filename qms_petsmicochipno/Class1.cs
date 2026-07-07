using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace qms_microchipvalidation
{
    public class ValidateMicrochipNumber : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider
                .GetService(typeof(IPluginExecutionContext));


            if (!context.InputParameters.Contains("Target"))
                return;


            Entity pet = (Entity)context.InputParameters["Target"];


            IOrganizationServiceFactory factory =
                (IOrganizationServiceFactory)serviceProvider
                .GetService(typeof(IOrganizationServiceFactory));


            IOrganizationService service =
                factory.CreateOrganizationService(context.UserId);



            string microchipNo = null;


            // Create / Update value
            if (pet.Contains("qms_microchipno"))
            {
                microchipNo =
                    pet.GetAttributeValue<string>("qms_microchipno");
            }
            else if (context.PreEntityImages.Contains("PreImage"))
            {
                Entity preImage =
                    context.PreEntityImages["PreImage"];

                microchipNo =
                    preImage.GetAttributeValue<string>("qms_microchipno");
            }


            if (string.IsNullOrWhiteSpace(microchipNo))
                return;



            QueryExpression query =
                new QueryExpression("qms_pets");

            query.ColumnSet =
                new ColumnSet("qms_application");


            query.Criteria.AddCondition(
                "qms_microchipno",
                ConditionOperator.Equal,
                microchipNo
            );


            // Ignore itself during update
            if (pet.Id != Guid.Empty)
            {
                query.Criteria.AddCondition(
                    "qms_petsid",
                    ConditionOperator.NotEqual,
                    pet.Id
                );
            }


            EntityCollection matchedPets =
                service.RetrieveMultiple(query);



            foreach (Entity matchedPet in matchedPets.Entities)
            {

                if (!matchedPet.Contains("qms_application"))
                    continue;


                EntityReference applicationRef =
                    matchedPet.GetAttributeValue<EntityReference>
                    ("qms_application");


                Entity application =
                    service.Retrieve(
                        "qms_application",
                        applicationRef.Id,
                        new ColumnSet("qms_applicationstatus")
                    );


                OptionSetValue status =
                    application.GetAttributeValue<OptionSetValue>
                    ("qms_applicationstatus");


                if (status == null)
                    continue;


                // Allow only Closed (7)
                if (status.Value != 7)
                {
                    throw new InvalidPluginExecutionException(
                        "This microchip number already exists in another application."
                    );
                }
            }
        }
    }
}