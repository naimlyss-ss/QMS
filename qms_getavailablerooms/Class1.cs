using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;


namespace qms_application_roomavailability_api
{
    public class GetAvailableRoom : IPlugin
    {

        public void Execute(IServiceProvider serviceProvider)
        {

            IPluginExecutionContext context =
                (IPluginExecutionContext)
                serviceProvider.GetService(typeof(IPluginExecutionContext));


            IOrganizationServiceFactory factory =
                (IOrganizationServiceFactory)
                serviceProvider.GetService(typeof(IOrganizationServiceFactory));


            IOrganizationService service =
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

                application =
                    service.Retrieve(
                        "qms_application",
                        applicationId,
                        new ColumnSet(
                            "qms_catteryaircon",
                            "qms_catteryfan",
                            "qms_kennelaircon",
                            "qms_kennelfan",
                            "qms_actualarrivaldate",
                            "qms_quarantineduration"
                        ));

            }
            catch
            {
                throw new InvalidPluginExecutionException(
                    "Application record not found.");
            }





            DateTime? arrivalDate =
                application.GetAttributeValue<DateTime?>(
                    "qms_actualarrivaldate");


            int? quarantineDuration =
                application.GetAttributeValue<int?>(
                    "qms_quarantineduration");



            if (!arrivalDate.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    "Actual arrival date is required.");
            }


            if (!quarantineDuration.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    "Quarantine duration is required.");
            }



            DateTime startDate =
                arrivalDate.Value.Date;


            DateTime endDate =
                startDate.AddDays(
                    quarantineDuration.Value);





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
                    "No room requirement found.");
            }





            List<AvailableRoomResult> results =
                new List<AvailableRoomResult>();




            foreach (RoomRequirement requirement in requirements)
            {

                results.Add(
                    GetAvailableRooms(
                        service,
                        requirement,
                        startDate,
                        endDate));

            }





            context.OutputParameters["AvailableRooms"] =
                JsonConvert.SerializeObject(results);

        }







        private void AddRequirement(
            List<RoomRequirement> list,
            Entity application,
            string field,
            string roomTypeName,
            string ventilationName,
            int roomType,
            int ventilationType)
        {


            int quantity =
                application.GetAttributeValue<int?>(field) ?? 0;



            if (quantity > 0)
            {

                list.Add(
                    new RoomRequirement
                    {
                        RoomType = roomType,
                        RoomTypeName = roomTypeName,
                        VentilationType = ventilationType,
                        VentilationTypeName = ventilationName,
                        RequiredRooms = quantity
                    });

            }

        }










        private AvailableRoomResult GetAvailableRooms(
            IOrganizationService service,
            RoomRequirement requirement,
            DateTime startDate,
            DateTime endDate)
        {


            QueryExpression roomQuery =
                new QueryExpression("qms_room");


            roomQuery.ColumnSet =
                new ColumnSet(
                    "qms_roomid",
                    "qms_name");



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





            List<Entity> availableRooms =
                new List<Entity>();






            foreach (Entity room in rooms.Entities)
            {


                QueryExpression bookingQuery =
                    new QueryExpression("qms_booking");



                bookingQuery.ColumnSet =
                    new ColumnSet(
                        "qms_startdate",
                        "qms_enddate");



                bookingQuery.Criteria.AddCondition(
                    "qms_room",
                    ConditionOperator.Equal,
                    room.Id);

                // Ignore completed/released bookings (status = 3)
                bookingQuery.Criteria.AddCondition(
                    "qms_bookingstatus",
                    ConditionOperator.NotEqual,
                    3);




                EntityCollection bookings =
                    service.RetrieveMultiple(
                        bookingQuery);




                bool conflict =
                    bookings.Entities.Any(b =>
                    {

                        DateTime bookingStart =
                            b.GetAttributeValue<DateTime>(
                                "qms_startdate").Date;



                        DateTime bookingEnd =
                            b.GetAttributeValue<DateTime>(
                                "qms_enddate").Date;




                        return
                            startDate <= bookingEnd &&
                            endDate >= bookingStart;

                    });





                if (!conflict)
                {
                    availableRooms.Add(room);
                }

            }






            if (availableRooms.Count < requirement.RequiredRooms)
            {
                throw new InvalidPluginExecutionException(
                    $"Not enough rooms available for {requirement.RoomTypeName} {requirement.VentilationTypeName}. " +
                    $"Required: {requirement.RequiredRooms}, Available: {availableRooms.Count}");
            }






            return new AvailableRoomResult
            {
                RoomType = requirement.RoomTypeName,

                VentilationType =
                    requirement.VentilationTypeName,

                RequiredRooms =
                    requirement.RequiredRooms,


                AvailableRooms =
                    availableRooms
                    .Select(r =>
                        new RoomInfo
                        {
                            RoomId = r.Id,
                            RoomName =
                                r.GetAttributeValue<string>(
                                    "qms_name")
                        })
                    .ToList()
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






    public class AvailableRoomResult
    {

        public string RoomType { get; set; }

        public string VentilationType { get; set; }

        public int RequiredRooms { get; set; }

        public List<RoomInfo> AvailableRooms { get; set; }

    }






    public class RoomInfo
    {

        public Guid RoomId { get; set; }

        public string RoomName { get; set; }

    }

}