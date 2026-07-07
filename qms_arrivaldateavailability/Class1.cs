using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace qms_application_availability_api
{
    public class GetAvailableRoomDates : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            var factory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            var service =
                factory.CreateOrganizationService(context.UserId);


            if (!context.InputParameters.Contains("ApplicationId"))
            {
                throw new InvalidPluginExecutionException(
                    "Application ID is required.");
            }


            Guid applicationId =
                (Guid)context.InputParameters["ApplicationId"];


            Entity application;

            try
            {
                application = service.Retrieve(
                    "qms_application",
                    applicationId,
                    new ColumnSet(
                        "qms_catteryaircon",
                        "qms_catteryfan",
                        "qms_kennelaircon",
                        "qms_kennelfan",
                        "qms_earliesteligiblearrivaldate",
                        "qms_latesteligiblearrivaldate"));
            }
            catch
            {
                throw new InvalidPluginExecutionException(
                    "Application record not found.");
            }



            DateTime? earliestDate =
                application.GetAttributeValue<DateTime?>(
                    "qms_earliesteligiblearrivaldate");

            DateTime? latestDate =
                application.GetAttributeValue<DateTime?>(
                    "qms_latesteligiblearrivaldate");


            if (!earliestDate.HasValue || !latestDate.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    "Eligible arrival date range is not configured.");
            }


            if (earliestDate.Value.Date > latestDate.Value.Date)
            {
                throw new InvalidPluginExecutionException(
                    "Eligible arrival date range is invalid.");
            }



            List<RoomRequirement> requirements =
                new List<RoomRequirement>();


            AddRequirement(
                requirements,
                application,
                "qms_kennelaircon",
                "Kennel",
                "Air-Con",
                1,
                1);


            AddRequirement(
                requirements,
                application,
                "qms_kennelfan",
                "Kennel",
                "Fan",
                1,
                2);


            AddRequirement(
                requirements,
                application,
                "qms_catteryaircon",
                "Cattery",
                "Air-Con",
                2,
                1);


            AddRequirement(
                requirements,
                application,
                "qms_catteryfan",
                "Cattery",
                "Fan",
                2,
                2);



            if (requirements.Count == 0)
            {
                throw new InvalidPluginExecutionException(
                    "No room requirement has been specified for this application.");
            }



            List<AvailabilityResult> results =
                new List<AvailabilityResult>();


            foreach (var requirement in requirements)
            {
                results.Add(
                    CalculateAvailability(
                        service,
                        requirement,
                        earliestDate.Value.Date,
                        latestDate.Value.Date));
            }



            context.OutputParameters["AvailableRoomDates"] =
                JsonConvert.SerializeObject(results);
        }





        private void AddRequirement(
            List<RoomRequirement> requirements,
            Entity application,
            string fieldName,
            string roomTypeName,
            string ventilationName,
            int roomType,
            int ventilationType)
        {

            int quantity =
                application.GetAttributeValue<int?>(fieldName) ?? 0;


            if (quantity > 0)
            {
                requirements.Add(new RoomRequirement
                {
                    RoomType = roomType,
                    RoomTypeName = roomTypeName,
                    VentilationType = ventilationType,
                    VentilationTypeName = ventilationName,
                    RequiredRooms = quantity
                });
            }
        }







        private AvailabilityResult CalculateAvailability(
            IOrganizationService service,
            RoomRequirement requirement,
            DateTime startDate,
            DateTime endDate)
        {


            // Get rooms
            QueryExpression roomQuery =
                new QueryExpression("qms_room");

            roomQuery.ColumnSet =
                new ColumnSet("qms_roomid");


            roomQuery.Criteria.AddCondition(
                "qms_roomtype",
                ConditionOperator.Equal,
                requirement.RoomType);


            roomQuery.Criteria.AddCondition(
                "qms_ventilationtype",
                ConditionOperator.Equal,
                requirement.VentilationType);



            EntityCollection rooms =
                service.RetrieveMultiple(roomQuery);



            List<Guid> roomIds =
                rooms.Entities
                .Select(r => r.Id)
                .ToList();



            if (roomIds.Count < requirement.RequiredRooms)
            {
                throw new InvalidPluginExecutionException(
                    $"Insufficient rooms configured for {requirement.RoomTypeName} {requirement.VentilationTypeName}. " +
                    $"Required: {requirement.RequiredRooms}, Available: {roomIds.Count}.");
            }






            // Get bookings
            List<Entity> bookings =
                new List<Entity>();


            if (roomIds.Count > 0)
            {
                QueryExpression bookingQuery =
                    new QueryExpression("qms_booking");


                bookingQuery.ColumnSet =
                    new ColumnSet(
                        "qms_room",
                        "qms_startdate",
                        "qms_enddate");


                bookingQuery.Criteria.AddCondition(
                    "qms_room",
                    ConditionOperator.In,
                    roomIds.Cast<object>().ToArray());



                EntityCollection bookingRecords =
                    service.RetrieveMultiple(bookingQuery);



                bookings =
                    bookingRecords.Entities.ToList();
            }






            List<string> availableDates =
                new List<string>();


            DateTime currentDate = startDate;



            while (currentDate <= endDate)
            {

                int bookedRooms =
                    bookings
                    .Where(b =>
                    {

                        DateTime bookingStart =
                            b.GetAttributeValue<DateTime>(
                                "qms_startdate").Date;


                        DateTime bookingEnd =
                            b.GetAttributeValue<DateTime>(
                                "qms_enddate").Date;


                        return currentDate >= bookingStart &&
                               currentDate <= bookingEnd;

                    })
                    .Select(b =>
                        b.GetAttributeValue<EntityReference>(
                            "qms_room").Id)
                    .Distinct()
                    .Count();



                int availableRooms =
                    roomIds.Count - bookedRooms;



                if (availableRooms >= requirement.RequiredRooms)
                {
                    availableDates.Add(
                        currentDate.ToString("yyyy-MM-dd"));
                }



                currentDate =
                    currentDate.AddDays(1);
            }




            if (availableDates.Count == 0)
            {
                throw new InvalidPluginExecutionException(
                    $"No available dates found for {requirement.RoomTypeName} {requirement.VentilationTypeName} " +
                    $"within the eligible arrival date range.");
            }



            return new AvailabilityResult
            {
                RoomType = requirement.RoomTypeName,
                VentilationType = requirement.VentilationTypeName,
                RequiredRooms = requirement.RequiredRooms,
                AvailableDates = availableDates
            };
        }
    }






    public class RoomRequirement
    {
        public int RoomType { get; set; }

        public string RoomTypeName { get; set; }

        public int VentilationType { get; set; }

        public string VentilationTypeName { get; set; }

        public int RequiredRooms { get; set; }
    }





    public class AvailabilityResult
    {
        public string RoomType { get; set; }

        public string VentilationType { get; set; }

        public int RequiredRooms { get; set; }

        public List<string> AvailableDates { get; set; }
    }
}