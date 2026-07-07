using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Linq;
using System.Security.Principal;

namespace qms_applicationrelatedpetsdata
{
    public class UpdateApplicationPetData : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)
                serviceProvider.GetService(typeof(IPluginExecutionContext));

            var serviceFactory = (IOrganizationServiceFactory)
                serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service = serviceFactory.CreateOrganizationService(context.UserId);

            Guid applicationId = Guid.Empty;

            // CREATE / UPDATE
            if (context.MessageName == "Create" ||
                context.MessageName == "Update")
            {
                if (!context.InputParameters.Contains("Target"))
                    return;

                var target = (Entity)context.InputParameters["Target"];

                if (target.Contains("qms_application"))
                {
                    applicationId =
                        target.GetAttributeValue<EntityReference>("qms_application").Id;
                }
                else if (context.PreEntityImages.Contains("PreImage"))
                {
                    var preImage = context.PreEntityImages["PreImage"];

                    if (preImage.Contains("qms_application"))
                    {
                        applicationId =
                            preImage.GetAttributeValue<EntityReference>("qms_application").Id;
                    }
                }
            }

            // DELETE
            else if (context.MessageName == "Delete")
            {
                if (context.PreEntityImages.Contains("PreImage"))
                {
                    var preImage = context.PreEntityImages["PreImage"];

                    if (preImage.Contains("qms_application"))
                    {
                        applicationId =
                            preImage.GetAttributeValue<EntityReference>("qms_application").Id;
                    }
                }
            }

            if (applicationId == Guid.Empty)
                return;

            UpdateApplication(service, applicationId);
        }

        private void UpdateApplication(
            IOrganizationService service,
            Guid applicationId)
        {
            var query = new QueryExpression("qms_pets")
            {
                ColumnSet = new ColumnSet(
                    "qms_name",
                    "qms_microchipno")
            };

            query.Criteria.AddCondition(
                "qms_application",
                ConditionOperator.Equal,
                applicationId);

            var pets = service.RetrieveMultiple(query);

            string petNames = string.Join(", ",
                pets.Entities
                    .Where(p => p.Contains("qms_name"))
                    .Select(p => p.GetAttributeValue<string>("qms_name"))
                    .Where(s => !string.IsNullOrWhiteSpace(s)));

            string microchips = string.Join(", ",
                pets.Entities
                    .Where(p => p.Contains("qms_microchipno"))
                    .Select(p => p.GetAttributeValue<string>("qms_microchipno"))
                    .Where(s => !string.IsNullOrWhiteSpace(s)));

            Entity application = new Entity(
                "qms_application",
                applicationId);

            application["qms_relatedpetnames"] = petNames;
            application["qms_relatedmicrochipsno"] = microchips;

            service.Update(application);
        }
    }
}