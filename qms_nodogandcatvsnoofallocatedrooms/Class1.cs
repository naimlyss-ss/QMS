using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace qms_nodogandcatvsnoofallocatedrooms
{
    public class ValidateAnimalRoomAllocation : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider
                .GetService(typeof(IPluginExecutionContext));


            IOrganizationServiceFactory factory =
                (IOrganizationServiceFactory)serviceProvider
                .GetService(typeof(IOrganizationServiceFactory));


            IOrganizationService service =
                factory.CreateOrganizationService(context.UserId);



            ITracingService tracing =
                (ITracingService)serviceProvider
                .GetService(typeof(ITracingService));



            if (!context.InputParameters.Contains("Target"))
                return;



            if (!(context.InputParameters["Target"] is Entity target))
                return;



            if (target.LogicalName != "qms_application")
                return;



            //
            // Retrieve current database values
            //
            Entity application =
                service.Retrieve(
                    "qms_application",
                    target.Id,
                    new ColumnSet(
                        "qms_noofcats",
                        "qms_catteryaircon",
                        "qms_catteryfan",
                        "qms_noofdogs",
                        "qms_kennelaircon",
                        "qms_kennelfan"
                    ));



            //
            // Merge incoming update values
            //
            foreach (var attribute in target.Attributes)
            {
                application[attribute.Key] =
                    attribute.Value;
            }



            //
            // Get values
            //
            int noOfCats =
                application.GetAttributeValue<int>(
                    "qms_noofcats");


            int catteryAircon =
                application.GetAttributeValue<int>(
                    "qms_catteryaircon");


            int catteryFan =
                application.GetAttributeValue<int>(
                    "qms_catteryfan");



            int noOfDogs =
                application.GetAttributeValue<int>(
                    "qms_noofdogs");


            int kennelAircon =
                application.GetAttributeValue<int>(
                    "qms_kennelaircon");


            int kennelFan =
                application.GetAttributeValue<int>(
                    "qms_kennelfan");



            //
            // Trace values for debugging
            //
            tracing.Trace(
                $"Cats={noOfCats}, " +
                $"CatteryAircon={catteryAircon}, " +
                $"CatteryFan={catteryFan}");


            tracing.Trace(
                $"Dogs={noOfDogs}, " +
                $"KennelAircon={kennelAircon}, " +
                $"KennelFan={kennelFan}");



            //
            // Validate cats
            //
            int totalCatteryRooms = catteryAircon + catteryFan;
            int requiredRooms = (int)Math.Ceiling(noOfCats / 3.0);

            if (totalCatteryRooms != requiredRooms)
            {
                throw new InvalidPluginExecutionException(
                    $"For {noOfCats} cat(s), exactly {requiredRooms} cattery room(s) must be allocated.");
            }



            //
            // Validate dogs
            //
            if (noOfDogs != kennelAircon + kennelFan)
            {
                throw new InvalidPluginExecutionException(
                    $"Number of dogs ({noOfDogs}) must equal " +
                    $"Airconditioned Kennel ({kennelAircon}) + " +
                    $"Fan Kennel ({kennelFan}).");
            }
        }
    }
}