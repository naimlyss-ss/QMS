using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace qms_bookrooms
{
    public class AllocateBookingsOnApplicationApprove : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = factory.CreateOrganizationService(context.UserId);

            if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity target))
                return;

            if (!target.Attributes.Contains("qms_applicationstatus"))
                return;

            int status = target.GetAttributeValue<OptionSetValue>("qms_applicationstatus").Value;
            if (status != 5) // Only trigger when status = 5 (Approved)
                return;

            Guid applicationId = target.Id;

            // 1. Get full application details safely
            Entity application = service.Retrieve("qms_application", applicationId, new ColumnSet("qms_actualarrivaldate", "qms_quarantineduration"));
            if (!application.Contains("qms_actualarrivaldate") || !application.Contains("qms_quarantineduration"))
            {
                throw new InvalidPluginExecutionException("Application is missing arrival date or quarantine duration.");
            }

            DateTime startDate = application.GetAttributeValue<DateTime>("qms_actualarrivaldate");
            int duration = application.GetAttributeValue<int>("qms_quarantineduration");
            DateTime endDate = startDate.AddDays(duration);

            // 2. Get and categorize pets
            QueryExpression petQuery = new QueryExpression("qms_pets")
            {
                ColumnSet = new ColumnSet("qms_petsid", "qms_species", "qms_name", "qms_petsize")
            };
            petQuery.Criteria.AddCondition("qms_application", ConditionOperator.Equal, applicationId);
            EntityCollection pets = service.RetrieveMultiple(petQuery);

            var dogs = new List<Entity>();
            var cats = new List<Entity>();

            foreach (var pet in pets.Entities)
            {
                int species = pet.GetAttributeValue<OptionSetValue>("qms_species")?.Value ?? 0;
                if (species == 1)      // 1 = Dog
                    dogs.Add(pet);
                else if (species == 2) // 2 = Cat
                    cats.Add(pet);
            }

            // Sort dogs biggest to smallest to ensure large dogs get large rooms first
            dogs = dogs.OrderByDescending(d => d.GetAttributeValue<OptionSetValue>("qms_petsize")?.Value ?? 1).ToList();

            // 3. Call Custom API for available rooms
            OrganizationRequest req = new OrganizationRequest("qms_getavailablerooms");
            req["ApplicationId"] = applicationId;
            OrganizationResponse resp = service.Execute(req);

            if (!resp.Results.Contains("AvailableRooms") || resp["AvailableRooms"] == null)
                throw new InvalidPluginExecutionException("No available rooms returned from the Custom API.");

            string json = resp["AvailableRooms"].ToString();
            var roomGroups = JsonConvert.DeserializeObject<List<RoomGroup>>(json);

            if (roomGroups == null || !roomGroups.Any())
                throw new InvalidPluginExecutionException("Available rooms list is empty.");

            // 4. Extract Room IDs and batch retrieve room attributes (Optimized to prevent timeouts)
            var allRoomIds = roomGroups.SelectMany(g => g.AvailableRooms).Select(r => Guid.Parse(r.RoomId)).Distinct().ToArray();
            var roomDetailsMap = new Dictionary<Guid, Entity>();

            if (allRoomIds.Any())
            {
                QueryExpression roomQuery = new QueryExpression("qms_room")
                {
                    ColumnSet = new ColumnSet("qms_capacity", "qms_roomsize")
                };
                roomQuery.Criteria.AddCondition("qms_roomid", ConditionOperator.In, allRoomIds.Cast<object>().ToArray());
                EntityCollection roomEntities = service.RetrieveMultiple(roomQuery);
                roomDetailsMap = roomEntities.Entities.ToDictionary(r => r.Id, r => r);
            }

            // Build our tracking room pool
            var rooms = new List<RoomSlot>();
            foreach (var group in roomGroups)
            {
                foreach (var r in group.AvailableRooms)
                {
                    Guid rId = Guid.Parse(r.RoomId);
                    if (!roomDetailsMap.TryGetValue(rId, out Entity roomEntity)) continue;

                    int capacity = roomEntity.GetAttributeValue<int>("qms_capacity");

                    rooms.Add(new RoomSlot
                    {
                        RoomId = rId,
                        RoomName = r.RoomName,
                        Capacity = capacity,
                        Remaining = capacity,
                        RoomType = group.RoomType, // e.g., "Dog", "Cat" 
                        RoomSize = roomEntity.GetAttributeValue<OptionSetValue>("qms_roomsize")?.Value ?? 1
                    });
                }
            }

            // 5. Allocate DOGS (Filtered strictly by Dog rooms)
            foreach (var dog in dogs)
            {
                int petSize = dog.GetAttributeValue<OptionSetValue>("qms_petsize")?.Value ?? 1;

                // FIX: Added string/type check to ensure dogs only go to Dog rooms
                var room = rooms
                    .Where(r => r.RoomType.Equals("Kennel", StringComparison.OrdinalIgnoreCase) &&
                                r.Remaining >= 1 &&
                                r.RoomSize >= petSize)
                    .OrderBy(r => r.RoomSize)
                    .FirstOrDefault();

                if (room == null)
                    throw new InvalidPluginExecutionException($"No suitable Dog room available for dog '{dog.GetAttributeValue<string>("qms_name")}' (Size: {petSize}).");

                CreateBooking(service, dog, room, applicationId, startDate, endDate);
                room.Remaining = 0; // Dogs occupy the entire room exclusively
            }

            // 6. Allocate CATS (Filtered strictly by Cat rooms)
            foreach (var cat in cats)
            {
                // FIX: Added string/type check to ensure cats only go to Cat rooms
                var room = rooms
                    .FirstOrDefault(r => r.RoomType.Equals("Cattery", StringComparison.OrdinalIgnoreCase) &&
                                         r.Remaining > 0);

                if (room == null)
                    throw new InvalidPluginExecutionException($"Not enough capacity in Cat rooms for cat '{cat.GetAttributeValue<string>("qms_name")}'.");

                CreateBooking(service, cat, room, applicationId, startDate, endDate);
                room.Remaining--; // Cats share rooms based on capacity
            }
        }

        private void CreateBooking(IOrganizationService service, Entity pet, RoomSlot room, Guid applicationId, DateTime start, DateTime end)
        {
            Entity booking = new Entity("qms_booking");
            booking["qms_name"] = pet.GetAttributeValue<string>("qms_name") ?? "Pet Booking";
            booking["qms_application"] = new EntityReference("qms_application", applicationId);
            booking["qms_room"] = new EntityReference("qms_room", room.RoomId);
            booking["qms_pet"] = new EntityReference("qms_pets", pet.Id);
            booking["qms_bookingstatus"] = new OptionSetValue(0);
            booking["qms_startdate"] = start;
            booking["qms_enddate"] = end;

            service.Create(booking);
        }

        // --- DTOs ---
        public class RoomGroup
        {
            public string RoomType { get; set; }
            public string VentilationType { get; set; }
            public int RequiredRooms { get; set; }
            public List<RoomItem> AvailableRooms { get; set; }
        }

        public class RoomItem
        {
            public string RoomId { get; set; }
            public string RoomName { get; set; }
        }

        public class RoomSlot
        {
            public Guid RoomId { get; set; }
            public string RoomName { get; set; }
            public int Capacity { get; set; }
            public int Remaining { get; set; }
            public string RoomType { get; set; }
            public int RoomSize { get; set; } // 1 = Small, 2 = Medium, 3 = Large
        }
    }
}