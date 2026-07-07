using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;


namespace qms_petroomtypevalidation
{
    public class ValidatePetRoomAllocation : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {

            IPluginExecutionContext context =
                (IPluginExecutionContext)
                serviceProvider.GetService(typeof(IPluginExecutionContext));


            if (!context.InputParameters.Contains("Target"))
                return;

            // Skip validation when the update is part of an amendment request workflow.
            IPluginExecutionContext parent = context.ParentContext;

            while (parent != null)
            {
                if ((parent.SharedVariables != null && parent.SharedVariables.Contains("AmendmentApplying")) ||
                    (string.Equals(parent.PrimaryEntityName, "qms_amendmentrequest", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(parent.MessageName, "Update", StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }

                parent = parent.ParentContext;
            }

            Entity pet =
                (Entity)context.InputParameters["Target"];


            if (pet.LogicalName != "qms_pets")
                return;



            // Skip unrelated updates
            if (context.MessageName == "Update")
            {
                if (!pet.Contains("qms_roomtype") &&
                   !pet.Contains("qms_application"))
                {
                    return;
                }
            }



            IOrganizationServiceFactory factory =
                (IOrganizationServiceFactory)
                serviceProvider.GetService(
                    typeof(IOrganizationServiceFactory));


            IOrganizationService service =
                factory.CreateOrganizationService(
                    context.UserId);



            /*
             * Get PreImage
             */

            Entity preImage = null;


            if (context.MessageName == "Update")
            {
                if (context.PreEntityImages.Contains("PreImage"))
                {
                    preImage =
                        context.PreEntityImages["PreImage"];
                }
                else
                {
                    throw new InvalidPluginExecutionException(
                        "PreImage is missing.");
                }
            }



            /*
             * Get Application
             */

            EntityReference applicationRef = null;


            if (pet.Contains("qms_application"))
            {
                applicationRef =
                    pet.GetAttributeValue<EntityReference>(
                        "qms_application");
            }
            else if (preImage != null)
            {
                applicationRef =
                    preImage.GetAttributeValue<EntityReference>(
                        "qms_application");
            }



            if (applicationRef == null)
            {
                throw new InvalidPluginExecutionException(
                    "Application is required.");
            }



            /*
             * Get New Room Type
             */

            OptionSetValue roomType = null;


            if (pet.Contains("qms_roomtype"))
            {
                roomType =
                    pet.GetAttributeValue<OptionSetValue>(
                        "qms_roomtype");
            }
            else if (preImage != null)
            {
                roomType =
                    preImage.GetAttributeValue<OptionSetValue>(
                        "qms_roomtype");
            }



            if (roomType == null)
            {
                throw new InvalidPluginExecutionException(
                    "Room type is required.");
            }



            /*
             * Retrieve Application Allocation
             */

            Entity application =
                service.Retrieve(
                    "qms_application",
                    applicationRef.Id,
                    new ColumnSet(
                        "qms_kennelaircon",
                        "qms_kennelfan",
                        "qms_catteryaircon",
                        "qms_catteryfan"
                    ));



            int kennelAirconAllowed =
                application.GetAttributeValue<int?>(
                    "qms_kennelaircon") ?? 0;


            int kennelFanAllowed =
                application.GetAttributeValue<int?>(
                    "qms_kennelfan") ?? 0;


            int catteryAirconAllowed =
                application.GetAttributeValue<int?>(
                    "qms_catteryaircon") ?? 0;


            int catteryFanAllowed =
                application.GetAttributeValue<int?>(
                    "qms_catteryfan") ?? 0;




            /*
             * Count Existing Pets
             */

            QueryExpression query =
                new QueryExpression("qms_pets");


            query.ColumnSet =
                new ColumnSet("qms_roomtype");


            query.Criteria.AddCondition(
                "qms_application",
                ConditionOperator.Equal,
                applicationRef.Id);



            // Ignore current pet during update
            if (context.MessageName == "Update")
            {
                query.Criteria.AddCondition(
                    "qms_petsid",
                    ConditionOperator.NotEqual,
                    pet.Id);
            }



            EntityCollection pets =
                service.RetrieveMultiple(query);



            int kennelAirconCount = 0;
            int kennelFanCount = 0;
            int catteryAirconCount = 0;
            int catteryFanCount = 0;



            foreach (Entity item in pets.Entities)
            {

                OptionSetValue itemRoomType =
                    item.GetAttributeValue<OptionSetValue>(
                        "qms_roomtype");


                if (itemRoomType == null)
                    continue;


                switch (itemRoomType.Value)
                {

                    case 1:
                        kennelAirconCount++;
                        break;


                    case 2:
                        kennelFanCount++;
                        break;


                    case 3:
                        catteryAirconCount++;
                        break;


                    case 4:
                        catteryFanCount++;
                        break;

                }

            }



            /*
             * Add Current Pet Selection
             */

            switch (roomType.Value)
            {

                case 1:
                    kennelAirconCount++;
                    break;


                case 2:
                    kennelFanCount++;
                    break;


                case 3:
                    catteryAirconCount++;
                    break;


                case 4:
                    catteryFanCount++;
                    break;

            }



            /*
             * Validate
             */

            if (kennelAirconCount > kennelAirconAllowed)
            {
                throw new InvalidPluginExecutionException(
                    $"Kennel Aircon allocation exceeded. Allowed: {kennelAirconAllowed}, Selected: {kennelAirconCount}");
            }



            if (kennelFanCount > kennelFanAllowed)
            {
                throw new InvalidPluginExecutionException(
                    $"Kennel Fan allocation exceeded. Allowed: {kennelFanAllowed}, Selected: {kennelFanCount}");
            }



            int requiredAirconRooms =
                (int)Math.Ceiling(catteryAirconCount / 3.0);

            if (requiredAirconRooms > catteryAirconAllowed)
            {
                throw new InvalidPluginExecutionException(
                    $"Cattery Airconditioned allocation exceeded. " +
                    $"Allowed rooms: {catteryAirconAllowed}, " +
                    $"Selected rooms: {requiredAirconRooms}. ");
            }

            int requiredFanRooms =
                (int)Math.Ceiling(catteryFanCount / 3.0);

            if (requiredFanRooms > catteryFanAllowed)
            {
                throw new InvalidPluginExecutionException(
                    $"Cattery Fan allocation exceeded. " +
                    $"Allowed rooms: {catteryFanAllowed}, " +
                    $"Selected rooms: {requiredFanRooms} .");
            }

        }
    }
}