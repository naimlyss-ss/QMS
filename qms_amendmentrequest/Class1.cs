using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace qms_amendmentrequest
{
    public class CreateAmendmentDetails : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(context.UserId);

            try
            {
                if (!context.InputParameters.Contains("Target"))
                    return;

                if (!(context.InputParameters["Target"] is Entity amendment))
                    return;

                if (amendment.LogicalName != "qms_amendmentrequest")
                    return;

                var requestType = amendment.GetAttributeValue<OptionSetValue>("qms_requesttype")?.Value;

                var applicationRef = amendment.GetAttributeValue<EntityReference>("qms_application");

                if (requestType == null || applicationRef == null)
                    return;

                var application = service.Retrieve(
                    "qms_application",
                    applicationRef.Id,
                    new ColumnSet("qms_actualarrivaldate")
                );

                switch (requestType.Value)
                {
                    case 1:
                        CreateDateDetail(service, amendment.Id, application);
                        break;

                    case 2:
                        CreateRoomDetails(service, amendment.Id, applicationRef.Id);
                        break;

                    case 3:
                        CreateDateDetail(service, amendment.Id, application);
                        CreateRoomDetails(service, amendment.Id, applicationRef.Id);
                        break;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException(ex.Message, ex);
            }
        }

        private void CreateDateDetail(
            IOrganizationService service,
            Guid amendmentId,
            Entity application)
        {
            var arrivalDate =
                application.GetAttributeValue<DateTime?>("qms_actualarrivaldate");

            if (arrivalDate == null)
                return;

            Entity detail = new Entity("qms_amendmentdetail");

            detail["qms_amendment"] =
                new EntityReference("qms_amendmentrequest", amendmentId);

            detail["qms_name"] = "Date";

            detail["qms_previousdata"] =
                arrivalDate.Value.ToString("yyyy-MM-dd");

            service.Create(detail);
        }

        private void CreateRoomDetails(
            IOrganizationService service,
            Guid amendmentId,
            Guid applicationId)
        {
            QueryExpression query = new QueryExpression("qms_pets");

            query.ColumnSet = new ColumnSet(
                "qms_name",
                "qms_roomtype");

            query.Criteria.AddCondition(
                "qms_application",
                ConditionOperator.Equal,
                applicationId);

            EntityCollection pets = service.RetrieveMultiple(query);

            foreach (Entity pet in pets.Entities)
            {
                string petName = pet.GetAttributeValue<string>("qms_name") ?? "";

                string roomType = "";

                if (pet.FormattedValues.Contains("qms_roomtype"))
                {
                    roomType = pet.FormattedValues["qms_roomtype"];
                }

                Entity detail = new Entity("qms_amendmentdetail");

                detail["qms_amendment"] =
                    new EntityReference("qms_amendmentrequest", amendmentId);

                // Amendment Detail Name = Pet Name
                detail["qms_name"] = petName;

                // Previous Data = Room Type label
                detail["qms_previousdata"] = roomType;

                service.Create(detail);
            }
        }
    }
}